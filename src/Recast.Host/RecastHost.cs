using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Core.Formats;
using Tools.Core.Presets;
using Tools.Core.Toolkit;
using Tools.Core.Watching;
using Tools.Engines;

namespace Recast.Host;

public sealed record FileRef(string Id, string Name, long Size, string? Path);
public sealed record Output(string Name, long Size, string Path);

/// <summary>
/// The engines' side of the app. The interface sends JSON messages ({id, method, params}); each gets one answer
/// ({id, result} or {id, error}), and <see cref="Send"/> also carries events ({event, data}). The other end is
/// web/src/core/native-backend.ts. Works the same behind WebView2, an Android WebView and the test server.
/// </summary>
public sealed class RecastHost : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly IShell _shell;
    private readonly ToolsHost _host;
    private readonly HostStore _store;
    private readonly Planning _planning;
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _jobs = new();
    private readonly ConcurrentDictionary<string, byte> _readable = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (double P, string? Error)> _installing = new();
    private readonly ConcurrentDictionary<string, FileStream> _incomingBytes = new();
    private readonly Dictionary<string, FolderWatcher> _watchers = [];
    private readonly HashSet<string> _missing = [];
    private readonly List<object> _held = [];
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "recast");
    private bool _ready, _watching;

    public RecastHost(IShell shell, string? dataFolder = null)
    {
        _shell = shell;
        _host = ToolsHost.Create(dataFolder);
        _store = new HostStore(_host.Data.Folder, _host.Data.Settings.Load().OutputFolder);
        _planning = new Planning(_host);
        // Pasted pictures and half-written results of an earlier run.
        try { if (Directory.Exists(_temp)) foreach (var d in Directory.GetDirectories(_temp)) if (Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddDays(-1)) Directory.Delete(d, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Messages for the interface. Raised on any thread.</summary>
    public event Action<string>? Send;

    /// <summary>The drop tray's part of the conversation: "plan" (with the formats) and "state" (how far its files are).</summary>
    public event Action<string, JsonObject>? Tray;

    /// <summary>True once the interface is up and listening.</summary>
    public bool Ready { get { lock (_held) return _ready; } }

    /// <summary>Asks the interface what these files can become; its own converters count too. Answers through <see cref="Tray"/>.</summary>
    public void AskPlan(int id, IReadOnlyList<string> paths) => Raise("trayPlan", new { Id = id, Files = paths.Select(p => new { Name = Path.GetFileName(p), Size = 0 }) });

    /// <summary>Starts converting files that were dropped on a format in the tray.</summary>
    public void StartFromTray(IReadOnlyList<string> paths, string target) => Raise("trayStart", new { Files = Expand(paths).OfType<FileRef>(), Target = target });

    public void CancelFromTray() => Raise("trayCancel", new { });

    /// <summary>Installs the engines chosen in the installer, one after another.</summary>
    public async Task GetEngines(IEnumerable<string> ids)
    {
        foreach (var id in ids.Where(i => _host.Manifest.Find(i) is not null && !_host.Engines.IsInstalled(i)))
            try { await GetEngine(id); } catch (Exception) { /* shown on the Engines page, with a button to try again */ }
    }

    public bool EdgeTray => _store.Read(s => s.EdgeTray);
    public bool Hotkey => _store.Read(s => s.Hotkey);
    public Plan Plan(IReadOnlyList<string> names) => _planning.Plan(names);

    private void Raise(string name, object data) => Send?.Invoke(JsonSerializer.Serialize(new { Event = name, Data = data }, Json));

    /* ---------- Messages ---------- */

    /// <summary>Handles one message and returns the answer. <paramref name="files"/> are paths that came along with it.</summary>
    public async Task<string> Handle(string message, IReadOnlyList<string?>? files = null)
    {
        var id = 0;
        try
        {
            var m = JsonNode.Parse(message)!;
            id = (int)m["id"]!;
            var result = await Run((string)m["method"]!, m["params"] as JsonObject ?? [], files);
            return JsonSerializer.Serialize(new { Id = id, Result = result }, Json);
        }
        catch (Exception e)
        {
            return JsonSerializer.Serialize(new { Id = id, Error = Explain(e) }, Json);
        }
    }

    private static string Explain(Exception e) => e switch
    {
        AggregateException { InnerException: { } inner } => Explain(inner),
        OperationCanceledException => "Cancelled.",
        HttpRequestException => "The download didn't work. Check your connection and try again.",
        UnauthorizedAccessException => "Recast isn't allowed to write there. Choose another folder in Settings.",
        _ => e.Message,
    };

    private static string Str(JsonObject p, string key) => (string?)p[key] ?? "";
    private static List<string> List(JsonObject p, string key) => (p[key] as JsonArray)?.Select(x => (string?)x ?? "").Where(x => x.Length > 0).ToList() ?? [];
    private static Dictionary<string, string> Map(JsonNode? n) => (n as JsonObject)?.ToDictionary(x => x.Key, x => x.Value?.ToString() ?? "") ?? [];

    private async Task<object?> Run(string method, JsonObject p, IReadOnlyList<string?>? files)
    {
        switch (method)
        {
            case "hello": return new { _shell.Platform, _shell.Version, Engines = Engines(), Rules = Rules(), Saves = Saves(), _shell.UserName };
            case "files": return Expand(files ?? List(p, "paths"));
            case "pick": return Expand(await _shell.PickFiles(Accept(Str(p, "accept"))));
            case "describe": return await Task.Run(() => Describe(Str(p, "path")));
            case "plan": return _planning.Plan((p["files"] as JsonArray ?? []).Select(f => (string)f!["name"]!).ToList());
            case "convert": return await Convert(p);
            case "cancel": if (_jobs.TryGetValue(Str(p, "job"), out var job)) await job.CancelAsync(); return null;
            case "put": return await Put(p);

            case "save": return null; // results are on disk already
            case "reveal": _shell.Reveal(Existing(Str(p, "path"))); return null;
            case "open": _shell.Open(Existing(Str(p, "path"))); return null;
            case "share": _shell.Share(List(p, "paths").Select(Existing).ToList()); return null;
            case "text": return await File.ReadAllTextAsync(Existing(Str(p, "path")));
            case "saveText":
            {
                if (await _shell.PickSave(Str(p, "name")) is not { } path) return null;
                await File.WriteAllTextAsync(path, Str(p, "text"));
                _shell.Written([path]);
                return path;
            }

            case "getEngine": await GetEngine(Str(p, "id")); return null;
            case "removeEngine": await RemoveEngine(Str(p, "id")); return null;
            case "suggestions": return await Task.Run(Suggestions);

            case "pickFolder": return await _shell.PickFolder() is { } folder ? new { Id = folder, Name = folder } : null;
            case "addRule": AddRule(p); return null;
            case "updateRule": if (p["on"] is { } on) ChangeRule(Str(p, "id"), r => r.On = (bool)on); return null;
            case "removeRule": _store.Change(s => s.Rules.RemoveAll(r => r.Id == Str(p, "id"))); Watch(); return null;
            case "watchReady": _watching = true; Watch(); return null;
            case "trayPlan": Tray?.Invoke("plan", p); return null;
            case "trayState": Tray?.Invoke("state", p); return null;
            case "incomingReady": Release(); return null;

            case "tools": return ToolList();
            case "runTool": return await RunTool(p);
            case "quality": _planning.Quality = (int?)p["value"] ?? 90; return null;
            case "theme": _shell.Theme(Str(p, "look"), Str(p, "mode")); return null;
            case "settings": return Settings();
            case "setSetting": return Set(Str(p, "key"), p["value"]);
            case "window": _shell.Window(Str(p, "action")); return null;
            default: throw new InvalidOperationException($"Unknown request: {method}");
        }
    }

    /* ---------- Files ---------- */

    /// <summary>True for files the person handed over or Recast made: the only ones the interface may read.</summary>
    public bool MayRead(string path) => _readable.ContainsKey(Path.GetFullPath(path)) && File.Exists(path);

    private FileRef? Ref(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        path = Path.GetFullPath(path);
        _readable[path] = 0;
        return new(Guid.NewGuid().ToString("N"), Path.GetFileName(path), new FileInfo(path).Length, path);
    }

    /// <summary>One entry per file, in order; a folder becomes the files inside it. Null for something without a path, such as a pasted picture.</summary>
    private List<FileRef?> Expand(IReadOnlyList<string?> paths)
    {
        const int most = 2000;
        var list = new List<FileRef?>();
        foreach (var path in paths)
            if (path is not null && Directory.Exists(path))
                list.AddRange(Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .Take(most).Order(StringComparer.CurrentCultureIgnoreCase).Select(Ref));
            else list.Add(Ref(path));
        return list;
    }

    private string Existing(string path) => File.Exists(path) || Directory.Exists(path) ? path : throw new FileNotFoundException("That file isn't there any more.");

    private static List<string> Accept(string accept)
    {
        var list = new List<string>();
        foreach (var part in accept.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (part.EndsWith("/*", StringComparison.Ordinal)) list.AddRange(Planning.ExtensionsOf(part[..^2]));
            else list.Add(part.TrimStart('.'));
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private string Describe(string path)
    {
        try
        {
            if (!File.Exists(path)) return "";
            switch (Planning.KindOf(path))
            {
                case "image":
                    using (var codec = SKCodec.Create(path)) return codec is null ? "" : $"{codec.Info.Width} × {codec.Info.Height}";
                case "pdf":
                    using (var pdf = UglyToad.PdfPig.PdfDocument.Open(path)) return pdf.NumberOfPages == 1 ? "1 page" : $"{pdf.NumberOfPages} pages";
                case "video" or "audio" when _host.Engines.ExecutablePath("ffmpeg") is { } exe:
                    var length = new Tools.Engines.Toolkit.Ffmpeg(() => exe).ProbeAsync(path, CancellationToken.None).GetAwaiter().GetResult().Duration;
                    var t = TimeSpan.FromSeconds(Math.Round(length));
                    return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
            }
        }
        catch (Exception) { /* unreadable here: the interface shows the format's name instead */ }
        return "";
    }

    /// <summary>
    /// Takes a file from the interface in pieces: a pasted picture, or a result its own converters made.
    /// Answers null until the last piece, then the finished file.
    /// </summary>
    private async Task<object?> Put(JsonObject p)
    {
        var key = Str(p, "key");
        var name = SafeName(Str(p, "name"));
        if ((bool?)p["drop"] == true) { Drop(key); return null; }
        var stream = _incomingBytes.GetOrAdd(key, _ =>
        {
            var dir = Path.Combine(_temp, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return File.Create(Path.Combine(dir, name));
        });
        await stream.WriteAsync(System.Convert.FromBase64String(Str(p, "data")));
        if ((bool?)p["last"] != true) return null;
        _incomingBytes.TryRemove(key, out _);
        await stream.DisposeAsync();
        var source = Str(p, "source");
        if (source.Length == 0) return Ref(stream.Name);
        var folder = FolderFor(source, (string?)p["ruleId"]);
        var dest = OutputPathResolver.Named(source, FormatRegistry.NameWithoutExtension(name), Path.GetExtension(name), folder);
        File.Move(stream.Name, dest);
        Directory.Delete(Path.GetDirectoryName(stream.Name)!, true);
        if ((bool?)p["count"] == true && (string?)p["ruleId"] is { Length: > 0 } rule) ChangeRule(rule, r => r.Done++);
        return Made([dest])[0];
    }

    private void Drop(string key)
    {
        if (!_incomingBytes.TryRemove(key, out var s)) return;
        s.Dispose();
        try { Directory.Delete(Path.GetDirectoryName(s.Name)!, true); } catch (IOException) { }
    }

    private static string SafeName(string name)
    {
        name = Path.GetFileName(name.Replace('\\', '/'));
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim('.', ' ').Length == 0 ? "file" : name;
    }

    /* ---------- Converting ---------- */

    /// <summary>Where a result goes: the rule's folder, the chosen folder, or beside the original when it can be written to.</summary>
    private string FolderFor(string source, string? ruleId)
    {
        string? folder = null;
        if (!string.IsNullOrEmpty(ruleId) && _store.Read(s => s.Rules.FirstOrDefault(r => r.Id == ruleId)?.Folder) is { } watched) folder = Path.Combine(watched, "Recast");
        else if (_shell.CanSaveBeside && _store.Read(s => s.OutputFolder) is null)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(source))!;
            if (!dir.StartsWith(_temp, StringComparison.OrdinalIgnoreCase) && CanWrite(dir)) return dir;
        }
        folder ??= _store.Read(s => s.OutputFolder) ?? _shell.DefaultOutput;
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            using var _ = new FileStream(Path.Combine(dir, $".recast-{Guid.NewGuid():N}"), FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private List<Output> Made(IReadOnlyList<string> paths)
    {
        _shell.Written(paths);
        return paths.Select(path =>
        {
            path = Path.GetFullPath(path);
            _readable[path] = 0;
            var size = Directory.Exists(path) ? new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : new FileInfo(path).Length;
            return new Output(Path.GetFileName(path), size, path);
        }).ToList();
    }

    private async Task<object?> Convert(JsonObject p)
    {
        var job = Str(p, "job");
        var paths = List(p, "paths");
        foreach (var path in paths) Existing(path);
        var cts = _jobs[job] = new CancellationTokenSource();
        try
        {
            var work = _planning.Resolve(Str(p, "target"), (int?)p["option"] ?? 0, paths, Map(p["input"]));
            var ruleId = (string?)p["ruleId"];
            var folder = FolderFor(paths[0], ruleId);
            var outputs = await Task.Run(async () =>
            {
                WorkProgress.Current = done => Raise("progress", new { Job = job, P = done });
                return work is ConvertWork c ? await RunPreset(c.Preset, paths, folder, cts.Token) : await RunAction((ToolWork)work, paths, folder, cts.Token);
            });
            if (!string.IsNullOrEmpty(ruleId)) ChangeRule(ruleId, r => r.Done++);
            return Made(outputs);
        }
        finally
        {
            _jobs.TryRemove(job, out _);
            cts.Dispose();
        }
    }

    private async Task<IReadOnlyList<string>> RunPreset(Preset preset, IReadOnlyList<string> paths, string folder, CancellationToken ct)
    {
        if (preset.MergeIntoOne || preset.TargetFormat == FormatRegistry.Folder)
        {
            // Joining, packing and unpacking live in the queue, which takes many files at once.
            preset.OutputFolder = folder;
            var report = WorkProgress.Current;
            ConversionJob? job = null;
            void Update(object? _, ConversionJob j) { if (j == Volatile.Read(ref job) && j.State == JobState.Running) report?.Invoke(j.Progress); }
            _host.Queue.JobUpdated += Update;
            try
            {
                Volatile.Write(ref job, _host.Queue.Enqueue(paths, preset));
                await using var stop = ct.Register(job!.Cancel);
                await job.Completion;
                ct.ThrowIfCancellationRequested();
                if (job.Results.FirstOrDefault(r => !r.Succeeded) is { } bad) throw new InvalidDataException(bad.Error);
                return job.Results.SelectMany(r => r.Outputs).ToList();
            }
            finally { _host.Queue.JobUpdated -= Update; }
        }
        var result = await _host.Service.ConvertAsync(paths[0], preset.TargetFormat, folder,
            new ConversionOptions { ImageQuality = preset.ImageQuality, MaxWidth = preset.MaxWidth, MaxHeight = preset.MaxHeight }, ct);
        ct.ThrowIfCancellationRequested();
        return result.Succeeded ? result.Outputs : throw new InvalidDataException(result.Error);
    }

    private async Task<IReadOnlyList<string>> RunAction(ToolWork work, IReadOnlyList<string> paths, string folder, CancellationToken ct)
    {
        var result = await work.Tool.RunAsync(new ToolRequest(Files: paths, Values: work.Values, OutputFolder: folder), ct);
        if (result.Files.Count > 0) return result.Files;
        var file = OutputPathResolver.Named(paths[0], FormatRegistry.NameWithoutExtension(paths[0]) + "-info", "txt", folder);
        await File.WriteAllTextAsync(file, result.Text ?? "", ct);
        return [file];
    }

    /* ---------- Tools ---------- */

    private List<object> ToolList()
    {
        var media = _host.Engines.IsInstalled("ffmpeg");
        var mediaIds = MediaToolIds;
        return _host.Tools.All.Where(t => t is not AliasTool).Select(t => (object)new
        {
            t.Id, t.Name, Blurb = Blurb(t), Group = t.Category,
            Files = t.Input switch { ToolInput.File => "one", ToolInput.Files or ToolInput.Folder => "many", _ => "none" },
            Accept = AcceptOf(t), Fields = Planning.FieldsOf(t), Blocked = !media && mediaIds.Contains(t.Id) ? "Needs FFmpeg" : null,
        }).ToList();
    }

    private static readonly HashSet<string> MediaToolIds = Tools.Engines.Toolkit.MediaTools.All(() => null).Select(t => t.Id).ToHashSet();

    private static string Blurb(ITool t) => t.Input switch
    {
        ToolInput.Text => t.Params.Count == 0 ? "Works on text you paste." : "Works on text, with options.",
        ToolInput.File => "Takes one file.", ToolInput.Files => "Takes one or more files.", ToolInput.Folder => "Takes files and folders.",
        _ => t.Params.Count == 0 ? "Makes one for you." : "Fill in the numbers.",
    };

    private static List<string> AcceptOf(ITool t)
    {
        var c = t.Category.ToLowerInvariant();
        var kind = c.Contains("pdf") ? "pdf" : c.Contains("image") ? "image" : c.Contains("video") ? "video" : c.Contains("audio") ? "audio" : null;
        return kind is null || t.Input is ToolInput.None or ToolInput.Text or ToolInput.Folder || t.Id.Contains("-to-pdf") || t.Id.Contains("sign") ? [] : Planning.ExtensionsOf(kind).ToList();
    }

    private async Task<object> RunTool(JsonObject p)
    {
        var tool = _host.Tools.Get(Str(p, "id"));
        var files = List(p, "paths");
        var values = Map(p["input"]).Where(v => v.Value.Length > 0).ToDictionary(v => v.Key, v => v.Value);
        values.Remove("$text", out var text);
        var folder = files.Count > 0 ? FolderFor(files[0], null) : _store.Read(s => s.OutputFolder) ?? _shell.DefaultOutput;
        Directory.CreateDirectory(folder);
        var result = await Task.Run(() => tool.RunAsync(new ToolRequest(text, files, values, folder)));
        return new { result.Text, Outputs = Made(result.Files) };
    }

    /* ---------- Engines ---------- */

    private static readonly Dictionary<string, (string About, string Adds)> EngineText = new()
    {
        ["ffmpeg"] = ("Video and audio at full speed, any size", "+10 formats"),
        ["libreoffice"] = ("Word, Excel and PowerPoint files", "+9 formats"),
        ["pandoc"] = ("Documents and e-books into each other", "+5 formats"),
        ["tesseract"] = ("Copy text from images and scans", "OCR in English"),
    };

    private List<object> Engines()
    {
        var phone = _shell.Platform == "android";
        var list = new List<object> { new { Id = "builtin", Name = "Built in", About = "Images, PDF, documents, data, archives", Adds = $"{FormatRegistry.Known.Count(f => f.Category is not (FormatCategory.Audio or FormatCategory.Video))} formats", State = "included" } };
        if (phone)
        {
            list.Add(new { Id = "ffmpeg", Name = "FFmpeg", About = "Video and audio", Adds = "+16 formats", State = "included" });
            list.Add(new { Id = "tesseract", Name = "Tesseract", About = "Copy text from images and scans", Adds = "OCR in English", State = "included" });
            return list;
        }
        foreach (var e in _host.Manifest.Engines)
        {
            var text = EngineText.GetValueOrDefault(e.Id, (e.Description, "More formats"));
            var here = e.Downloads.GetValueOrDefault(EnginePlatform.Current);
            var busy = _installing.TryGetValue(e.Id, out var i);
            list.Add(new
            {
                e.Id, e.Name, About = text.Item1, Adds = text.Item2, Size = here is null ? null : $"{Math.Round(here.SizeBytes / 1e6)} MB",
                State = busy && i.Error is null ? "loading" : _host.Engines.IsInstalled(e.Id) ? "ready" : busy ? "error" : here is null ? "unavailable" : "available",
                Progress = busy && i.Error is null ? i.P : (double?)null, Note = busy ? i.Error : null,
            });
        }
        return list;
    }

    private void EnginesChanged() => Raise("engines", new { Engines = Engines() });

    public async Task GetEngine(string id)
    {
        var entry = _host.Manifest.Find(id) ?? throw new InvalidOperationException("Recast doesn't know this engine.");
        if (!_installing.TryAdd(id, (0, null)) && _installing[id].Error is null) return;
        _installing[id] = (0, null);
        EnginesChanged();
        var last = 0.0;
        try
        {
            await _host.CreateInstaller(_http).InstallAsync(entry, EnginePlatform.Current, new Steps(v =>
            {
                if (v - last < 0.01 && v < 1) return;
                last = v;
                _installing[id] = (v, null);
                EnginesChanged();
            }));
            _installing.TryRemove(id, out _);
            _host.Reload();
        }
        catch (Exception e) { _installing[id] = (0, Explain(e)); throw; }
        finally { EnginesChanged(); }
    }

    private async Task RemoveEngine(string id)
    {
        await _host.CreateInstaller(_http).UninstallAsync(id);
        _host.Reload();
        EnginesChanged();
    }

    /// <summary>Reports on the calling thread, so the last value never arrives after the end.</summary>
    private sealed class Steps(Action<double> on) : IProgress<double> { public void Report(double value) => on(value); }

    /* ---------- Watched folders ---------- */

    private List<object> Rules()
    {
        lock (_watchers)
            return _store.Read(s => s.Rules.Select(r => (object)new { r.Id, r.Folder, r.From, r.To, r.ToLabel, r.Option, r.On, r.Done, State = _missing.Contains(r.Id) ? "missing" : "ok" }).ToList());
    }

    private void AddRule(JsonObject p)
    {
        var folder = Path.GetFullPath(Str(p, "folder"));
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("That folder isn't there.");
        if (_store.Read(s => s.Rules.Any(r => r.Folder.Equals(folder, StringComparison.OrdinalIgnoreCase) && r.From == Str(p, "from")))) throw new InvalidOperationException("Recast already watches this folder for those files.");
        _store.Change(s => s.Rules.Add(new FolderRule { Folder = folder, From = Str(p, "from"), To = Str(p, "to"), ToLabel = Str(p, "toLabel"), Option = (int?)p["option"] ?? 0 }));
        Watch();
    }

    private void ChangeRule(string id, Action<FolderRule> change)
    {
        _store.Change(s => { if (s.Rules.FirstOrDefault(r => r.Id == id) is { } r) change(r); });
        Watch();
    }

    private static bool Matches(string from, string path) =>
        from.StartsWith('*') ? Planning.KindOf(path) == from[1..]
        : Path.GetExtension(path).TrimStart('.').ToLowerInvariant() is var ext && (ext == from || (from == "heic" && ext == "heif"));

    /// <summary>Starts and stops watchers so they fit the rules.</summary>
    private void Watch()
    {
        lock (_watchers)
        {
            var want = _watching ? _store.Read(s => s.Rules.Where(r => r.On).ToList()) : [];
            foreach (var gone in _watchers.Keys.Except(want.Select(r => r.Id)).ToList()) { _watchers[gone].Dispose(); _watchers.Remove(gone); }
            _missing.Clear();
            foreach (var rule in want)
            {
                if (!Directory.Exists(rule.Folder)) { _missing.Add(rule.Id); continue; }
                if (_watchers.ContainsKey(rule.Id)) continue;
                var watcher = new FolderWatcher(new Tools.Core.Watching.WatchRule { Id = rule.Id, Folder = rule.Folder }, path => Matches(rule.From, path), TimeSpan.FromSeconds(1.2));
                watcher.Found += path => { if (Ref(path) is { } file) Raise("watched", new { Rule = rule, Files = new[] { file } }); };
                watcher.Start();
                _watchers[rule.Id] = watcher;
            }
        }
        Raise("rules", new { Rules = Rules() });
    }

    /* ---------- Files from the system ---------- */

    /// <summary>Hands over files from Explorer, the share sheet or the drop tray; with a target they start right away.</summary>
    public void Incoming(IReadOnlyList<string> paths, string? target = null, int? option = null)
    {
        var files = Expand(paths).OfType<FileRef>().ToList();
        if (files.Count == 0) return;
        var data = new { Files = files, Target = target, Option = option };
        lock (_held) if (!_ready) { _held.Add(data); return; }
        Raise("incoming", data);
    }

    private void Release()
    {
        List<object> waiting;
        lock (_held) { _ready = true; waiting = [.. _held]; _held.Clear(); }
        foreach (var data in waiting) Raise("incoming", data);
    }

    public void Navigate(string to) => Raise("navigate", new { To = to });

    /* ---------- Suggestions ---------- */

    private List<object> Suggestions()
    {
        var files = _shell.UsualFolders.Where(Directory.Exists).SelectMany(d =>
        {
            try { return new DirectoryInfo(d).EnumerateFiles().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
        }).ToList();
        var list = new List<object>();
        List<FileRef> Refs(IEnumerable<FileInfo> f) => f.Select(x => Ref(x.FullName)).OfType<FileRef>().ToList();
        string In(IEnumerable<FileInfo> f) => f.Select(x => x.Directory?.Name).Distinct().ToList() is [var one] ? one! : "your folders";

        var heic = files.Where(f => f.Extension.ToLowerInvariant() is ".heic" or ".heif").Take(200).ToList();
        if (heic.Count > 0) list.Add(new { Id = "heic", Category = "image", Title = heic.Count == 1 ? "1 HEIC photo" : $"{heic.Count} HEIC photos", Text = $"In {In(heic)}. JPG opens everywhere.", Button = "To JPG", Run = "files", Files = Refs(heic), Target = "f:jpg" });
        var video = files.Where(f => f.Length > 100_000_000 && Planning.KindOf(f.Name) == "video").MaxBy(f => f.Length);
        if (video is not null) list.Add(new { Id = "shrink", Category = "video", Title = video.Name, Text = $"{(video.Length >= 1e9 ? $"{video.Length / 1e9:0.0} GB" : $"{video.Length / 1e6:0} MB")} in {In([video])}.", Button = "Shrink", Run = "files", Files = Refs([video]), Target = "a:Compress", Option = 0 });
        var pdfs = files.Where(f => f.Extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) && f.LastWriteTime > DateTime.Now.AddDays(-14)).OrderBy(f => f.LastWriteTime).Take(30).ToList();
        if (pdfs.Count > 1) list.Add(new { Id = "merge", Category = "pdf", Title = $"{pdfs.Count} new PDFs", Text = $"In {In(pdfs)}. Join them into one.", Button = "Merge", Run = "files", Files = Refs(pdfs), Target = "a:Merge" });

        object[] usual =
        [
            new { Id = "heic", Category = "image", Title = "HEIC photos to JPG", Text = "iPhone photos that open everywhere.", Button = "Convert", Run = "pick", Accept = ".heic,.heif", Target = "f:jpg" },
            new { Id = "shrink", Category = "video", Title = "Shrink a video", Text = "Smaller file, close to the same look.", Button = "Shrink", Run = "pick", Accept = "video/*", Target = "a:Compress", Option = 0 },
            new { Id = "scan", Category = "pdf", Title = "Text from a scan", Text = "Read the words in a picture or PDF.", Button = "Copy text", Run = "pick", Accept = "image/*,.pdf", Target = "text" },
        ];
        static string IdOf(object o) => (string)o.GetType().GetProperty("Id")!.GetValue(o)!;
        list.AddRange(usual.Where(u => list.All(l => IdOf(l) != IdOf(u))));
        return list.Take(3).ToList();
    }

    /* ---------- Settings ---------- */

    private object Settings() => new
    {
        OutputFolder = _store.Read(s => s.OutputFolder ?? s.LastFolder) ?? _shell.DefaultOutput, Beside = _store.Read(s => s.OutputFolder) is null,
        EdgeTray, Hotkey, Startup = _shell.GetSwitch("startup"), ContextMenu = _shell.GetSwitch("contextMenu"),
    };

    private object Set(string key, JsonNode? value)
    {
        switch (key)
        {
            case "beside": _store.Change(s => s.OutputFolder = (bool)value! ? null : s.LastFolder ?? _shell.DefaultOutput); break;
            case "outputFolder": _store.Change(s => s.OutputFolder = s.LastFolder = (string)value!); break;
            case "edgeTray": _store.Change(s => s.EdgeTray = (bool)value!); _shell.SetSwitch(key, (bool)value!); break;
            case "hotkey": _store.Change(s => s.Hotkey = (bool)value!); _shell.SetSwitch(key, (bool)value!); break;
            case "startup" or "contextMenu": _shell.SetSwitch(key, (bool)value!); break;
            default: throw new InvalidOperationException($"Unknown setting: {key}");
        }
        Raise("saves", new { Text = Saves() });
        return Settings();
    }

    public string Saves()
    {
        var device = _shell.Platform == "android" ? "phone" : "PC";
        if (!_shell.CanSaveBeside) return $"Saves to {string.Join(" › ", _shell.DefaultOutput.Split('/').TakeLast(2))}. Nothing leaves this {device}.";
        return _store.Read(s => s.OutputFolder) is { } folder ? $"Saves to {Path.GetFileName(folder.TrimEnd('\\', '/'))}. Nothing leaves this {device}." : $"Saves next to the original. Nothing leaves this {device}.";
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var job in _jobs.Values) try { await job.CancelAsync(); } catch (ObjectDisposedException) { }
        lock (_watchers) { foreach (var w in _watchers.Values) w.Dispose(); _watchers.Clear(); }
        foreach (var key in _incomingBytes.Keys) Drop(key);
        _http.Dispose();
        await _host.DisposeAsync();
    }
}
