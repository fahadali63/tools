using Tools.Core.Toolkit;
using Tools.Core.Conversion;
using Tools.Core.Formats;
using Tools.Core.Presets;
using Tools.Core.Watching;
using Tools.Engines;

// The command line shares the app's data folder, presets and installed engines. Everything runs on this device.

if (args.Length == 0 || args[0] is "help" or "-h" or "--help")
{
    Console.WriteLine("""
        tools convert <format> <files...> [--out DIR] [--pages 1-3,5] [--max-width N] [--max-height N] [--quality N]
        tools merge <files...> [--out DIR]          Join into one PDF (pictures and documents are converted first)
        tools split <file.pdf> --every N [--out DIR]
        tools pages <file.pdf> <1-3,5> [--out DIR]  Keep only some pages
        tools pack <zip|tar|tgz> <files or folders...> [--out DIR]
        tools unpack <archives...> [--out DIR]
        tools formats <format>                      What a format can become now
        tools engines [list | install <id> | remove <id>]
        tools watch <folder> <format>               Convert new files until Ctrl+C
        tools tools [search words]                  List the tools
        tools tool <id> [files...] [--text T] [--<option> value...]
                                                    Run one tool. Text can also come from stdin.
        """);
    return 0;
}

var (positional, options) = Parse(args.Skip(1));
string? Opt(string name) => options.GetValueOrDefault(name);
int IntOpt(string name) => Opt(name) is { } v && int.TryParse(v, out var n) ? n : 0;
var outDir = Opt("out");

await using var host = ToolsHost.Create();

try
{
    switch (args[0])
    {
        case "convert" when positional.Count >= 2:
            return await RunJob(new Preset
            {
                TargetFormat = positional[0].TrimStart('.').ToLowerInvariant(),
                OutputFolder = outDir,
                Pages = Opt("pages") ?? "",
                MaxWidth = IntOpt("max-width"),
                MaxHeight = IntOpt("max-height"),
                ImageQuality = IntOpt("quality") is > 0 and var q ? q : 90,
            }, positional.Skip(1).ToList());

        case "merge" when positional.Count >= 2:
            return await RunJob(new Preset { TargetFormat = "pdf", MergeIntoOne = true, OutputFolder = outDir }, positional);

        case "pack" when positional.Count >= 2:
            return await RunJob(new Preset { TargetFormat = positional[0], MergeIntoOne = true, OutputFolder = outDir }, positional.Skip(1).ToList());

        case "unpack" when positional.Count >= 1:
            return await RunJob(new Preset { TargetFormat = FormatRegistry.Folder, OutputFolder = outDir }, positional);

        case "split" when positional.Count == 1 && IntOpt("every") > 0:
            foreach (var part in PdfTools.Split(positional[0], IntOpt("every"), outDir))
                Console.WriteLine(part);
            return 0;

        case "pages" when positional.Count == 2:
        {
            var output = OutputPathResolver.Named(positional[0], FormatRegistry.NameWithoutExtension(positional[0]) + "_pages", "pdf", outDir);
            PdfTools.ExtractPages(positional[0], output, positional[1]);
            Console.WriteLine(output);
            return 0;
        }

        case "formats" when positional.Count == 1:
        {
            var from = FormatRegistry.FindByPath("x." + positional[0]) ?? FormatRegistry.FindById(positional[0]);
            if (from is null) { Console.Error.WriteLine($"Unknown format: {positional[0]}"); return 2; }
            Console.WriteLine(string.Join(", ", host.Planner.TargetsFrom(from.Id).Order()));
            return 0;
        }

        case "engines":
            return await Engines(positional);

        case "tools":
            foreach (var group in (positional.Count == 0 ? host.Tools.All : host.Tools.Search(string.Join(' ', positional))).GroupBy(t => t.Category))
            {
                Console.WriteLine(group.Key);
                foreach (var t in group) Console.WriteLine($"  {t.Id,-28} {t.Name}");
            }
            return 0;

        case "tool" when positional.Count >= 1:
            return await RunTool(positional[0], positional.Skip(1).ToList());

        case "watch" when positional.Count == 2:
        {
            var rule = new WatchRule { Folder = positional[0] };
            using var watcher = new FolderWatcher(rule, new Preset { TargetFormat = positional[1] }, host.Queue);
            watcher.JobStarted += job => _ = job.Completion.ContinueWith(_ => Print(job), TaskScheduler.Default);
            watcher.Start();
            Console.WriteLine($"Watching {Path.GetFullPath(positional[0])}. Press Ctrl+C to stop.");
            var stop = new TaskCompletionSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
            await stop.Task;
            return 0;
        }
    }
}
catch (Exception ex) when (ex is ToolException or IOException or FormatException or InvalidDataException or ArgumentException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

Console.Error.WriteLine("Unknown or incomplete command. Run 'tools help'.");
return 2;

async Task<int> RunJob(Preset preset, IReadOnlyList<string> files)
{
    var availability = PresetAvailability.Check(host.Planner, preset, files);
    if (!availability.CanRun)
    {
        Console.Error.WriteLine(availability.Reason);
        return 1;
    }
    var job = host.Queue.Enqueue(files.Select(Path.GetFullPath).ToList(), preset);
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; job.Cancel(); };
    await job.Completion;
    Print(job);
    return job.State == JobState.Completed ? 0 : 1;
}

async Task<int> RunTool(string id, List<string> files)
{
    var tool = host.Tools.Get(id);
    if (options.Count == 0 && files.Count == 0 && tool.Input == ToolInput.Text && !Console.IsInputRedirected)
    {
        Console.WriteLine($"{tool.Name} ({tool.Category})");
        foreach (var p in tool.Params)
            Console.WriteLine($"  --{p.Name,-18} {p.Label}" + (p.Choices is { } c ? $" [{string.Join("|", c)}]" : "") + (p.Default is { } d ? $" (default {d})" : ""));
        return 0;
    }
    var text = Opt("text") ?? (tool.Input == ToolInput.Text && Console.IsInputRedirected ? await Console.In.ReadToEndAsync() : null);
    var values = options.Where(kv => kv.Key is not ("text" or "out")).ToDictionary(kv => kv.Key, kv => kv.Value);
    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
    var result = await tool.RunAsync(new ToolRequest(text, files.Select(Path.GetFullPath).ToList(), values, outDir), cts.Token);
    if (result.Text != null) Console.WriteLine(result.Text);
    foreach (var f in result.Files) Console.WriteLine(f);
    return 0;
}

static void Print(ConversionJob job)
{
    foreach (var r in job.Results)
        if (r.Succeeded)
            foreach (var output in r.Outputs) Console.WriteLine($"{r.Source} -> {output}");
        else
            Console.Error.WriteLine($"{r.Source}: {r.Error}");
    if (job.State == JobState.Cancelled) Console.Error.WriteLine("Cancelled.");
}

async Task<int> Engines(List<string> a)
{
    var verb = a.Count > 0 ? a[0] : "list";
    if (verb == "list")
    {
        foreach (var e in host.Manifest.Engines)
        {
            var installed = host.Engines.InstalledVersion(e.Id);
            Console.WriteLine($"{e.Id,-12} {(installed is null ? "not installed" : "installed " + installed),-22} {e.Description}");
        }
        return 0;
    }
    if (a.Count < 2) { Console.Error.WriteLine("Name an engine."); return 2; }
    var entry = host.Manifest.Find(a[1]);
    if (entry is null) { Console.Error.WriteLine($"Unknown engine: {a[1]}"); return 2; }
    if (verb == "remove")
    {
        host.Engines.Remove(entry.Id);
        Console.WriteLine($"Removed {entry.Name}.");
        return 0;
    }
    if (verb == "install")
    {
        using var http = new HttpClient();
        var last = -1;
        var progress = new Progress<double>(p =>
        {
            var pct = (int)(p * 100);
            if (pct / 10 != last / 10) { last = pct; Console.WriteLine($"{pct}%"); }
        });
        try
        {
            await host.CreateInstaller(http).InstallAsync(entry, Tools.Core.Engines.EnginePlatform.Current, progress);
        }
        catch (Exception ex) when (ex is Tools.Core.Engines.EngineInstallException or HttpRequestException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        Console.WriteLine($"Installed {entry.Name} {entry.Version}.");
        return 0;
    }
    Console.Error.WriteLine($"Unknown engines command: {verb}");
    return 2;
}

static (List<string> Positional, Dictionary<string, string> Options) Parse(IEnumerable<string> items)
{
    var positional = new List<string>();
    var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    using var e = items.GetEnumerator();
    while (e.MoveNext())
    {
        if (e.Current.StartsWith("--", StringComparison.Ordinal) && e.Current.Length > 2)
            options[e.Current[2..]] = e.MoveNext() ? e.Current : "";
        else
            positional.Add(e.Current);
    }
    return (positional, options);
}
