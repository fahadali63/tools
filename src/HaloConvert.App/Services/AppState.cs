using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Threading;
using Tools.Core.Conversion;
using Tools.Core.Formats;
using Tools.Core.Presets;
using Tools.Core.Storage;
using Tools.Core.Toolkit;
using Tools.Engines;

namespace HaloConvert.Services;

public enum WorkState { Waiting, Running, Done, Failed, Cancelled }

/// <summary>One row in the queue: a conversion job or a tool run.</summary>
public sealed class WorkItem
{
    public required string Title { get; init; }
    public required string Detail { get; set; }
    public WorkState State { get; set; } = WorkState.Waiting;
    public double Progress { get; set; }
    public List<string> Outputs { get; } = [];
    public string? Error { get; set; }
    public long InputBytes { get; init; }
    public DateTime Started { get; } = DateTime.Now;
    public Action? Cancel { get; init; }
}

/// <summary>A finished piece of work, shown as a toast.</summary>
public sealed record Completed(string Title, string Detail, IReadOnlyList<string> Outputs, bool Failed);

/// <summary>
/// The app's single view of the backend. Wraps <see cref="ToolsHost"/>, records history and raises UI-thread events.
/// </summary>
public sealed class AppState
{
    public ToolsHost Host { get; }
    public IPlatform Platform { get; }
    public ObservableCollection<WorkItem> Queue { get; } = [];

    public event Action? QueueChanged;
    public event Action<Completed>? Finished;
    public event Action? HistoryChanged;
    public event Action? EnginesChanged;

    private readonly Dictionary<ConversionJob, (WorkItem Item, Stopwatch Clock)> _jobs = [];
    private readonly HashSet<ConversionJob> _finished = [];

    public AppState(ToolsHost host, IPlatform platform)
    {
        Host = host;
        Platform = platform;
        host.Queue.JobUpdated += (_, job) => Dispatcher.UIThread.Post(() => OnJob(job));
    }

    public AppSettings Settings => Host.Data.Settings.Load();

    public void SaveSettings(Action<AppSettings> change)
    {
        var s = Host.Data.Settings.Load();
        change(s);
        Host.Data.Settings.Save(s);
    }

    /// <summary>Where results go: the setting, or next to the source when it is empty.</summary>
    public string? OutputFolder => string.IsNullOrWhiteSpace(Settings.OutputFolder) ? Platform.DefaultOutput : Settings.OutputFolder;

    public void ReloadEngines()
    {
        Host.Reload();
        EnginesChanged?.Invoke();
    }

    /// <summary>Converts <paramref name="files"/> with a preset.</summary>
    public void Convert(IReadOnlyList<string> files, Preset preset, string title)
    {
        var copy = new Preset
        {
            Name = preset.Name, TargetFormat = preset.TargetFormat, ImageQuality = preset.ImageQuality,
            MaxWidth = preset.MaxWidth, MaxHeight = preset.MaxHeight, Pages = preset.Pages,
            MergeIntoOne = preset.MergeIntoOne, OutputFolder = preset.OutputFolder ?? OutputFolder,
        };
        var job = Host.Queue.Enqueue(files, copy);
        if (!_jobs.ContainsKey(job)) Track(job, title);
    }

    private (WorkItem, Stopwatch) Track(ConversionJob job, string title)
    {
        var item = new WorkItem
        {
            Title = title,
            Detail = Describe(job.Sources),
            InputBytes = job.Sources.Sum(SizeOf),
            Cancel = job.Cancel,
        };
        var entry = (item, Stopwatch.StartNew());
        _jobs[job] = entry;
        Queue.Insert(0, item);
        QueueChanged?.Invoke();
        return entry;
    }

    private void OnJob(ConversionJob job)
    {
        // Updates are posted from worker threads, so a stale one can arrive after the job was wrapped up.
        if (_finished.Contains(job)) return;
        if (!_jobs.TryGetValue(job, out var entry))
            entry = Track(job, $"Convert to {job.Preset.Name}");
        var (item, clock) = entry;
        item.Progress = job.Progress;
        item.State = job.State switch
        {
            JobState.Queued => WorkState.Waiting,
            JobState.Running => WorkState.Running,
            JobState.Completed => WorkState.Done,
            JobState.Failed => WorkState.Failed,
            _ => WorkState.Cancelled,
        };
        QueueChanged?.Invoke();
        if (job.State is JobState.Queued or JobState.Running) return;

        _jobs.Remove(job);
        _finished.Add(job);
        var results = job.Results;
        item.Outputs.AddRange(results.SelectMany(r => r.Outputs));
        var errors = results.Where(r => !r.Succeeded).ToList();
        item.Error = errors.Count > 0 ? $"{Path.GetFileName(errors[0].Source)}: {errors[0].Error}" : null;

        var perFile = clock.Elapsed.TotalMilliseconds / Math.Max(1, results.Count);
        var history = Host.Data.History.Load();
        foreach (var r in results)
            history.Add(new HistoryEntry
            {
                Source = r.Source,
                Output = r.Output,
                Error = r.Error,
                PresetName = job.Preset.Name,
                Engine = EngineFor(r.Source, job.Preset.TargetFormat),
                DurationMs = (long)perFile,
                InputBytes = SizeOf(r.Source),
                OutputBytes = r.Outputs.Sum(SizeOf),
            });
        Host.Data.History.Save(history);
        HistoryChanged?.Invoke();

        var ok = results.Count(r => r.Succeeded);
        var target = job.Preset.TargetFormat.ToUpperInvariant();
        string headline, detail;
        if (job.State == JobState.Cancelled) { headline = "Conversion cancelled"; detail = item.Detail; }
        else if (errors.Count == 0)
        {
            headline = job.Preset.MergeIntoOne ? $"Made one {target} from {Plural(results.Count == 1 ? job.Sources.Count : results.Count, "file")}"
                : $"Converted {Plural(ok, "file")} to {target}";
            detail = Savings(item.InputBytes, item.Outputs.Sum(SizeOf));
        }
        else
        {
            headline = ok > 0 ? $"Converted {ok} of {results.Count} files" : "Couldn't convert";
            detail = item.Error!;
        }
        item.Detail = detail;
        QueueChanged?.Invoke();
        Finished?.Invoke(new Completed(headline, detail, item.Outputs, errors.Count > 0 || job.State == JobState.Cancelled));
    }

    /// <summary>Runs a tool in the background and reports it like a conversion.</summary>
    public async Task<ToolResult?> RunTool(ITool tool, ToolRequest request, bool toast = true)
    {
        var cts = new CancellationTokenSource();
        var item = new WorkItem
        {
            Title = tool.Name,
            Detail = request.InputFiles.Count > 0 ? Describe(request.InputFiles) : "Running",
            State = WorkState.Running,
            InputBytes = request.InputFiles.Sum(SizeOf),
            Cancel = cts.Cancel,
        };
        Queue.Insert(0, item);
        QueueChanged?.Invoke();
        var clock = Stopwatch.StartNew();
        try
        {
            var result = await Task.Run(() => tool.RunAsync(request with { OutputFolder = request.OutputFolder ?? OutputFolder ?? DefaultToolFolder(request) }, cts.Token), cts.Token);
            item.State = WorkState.Done;
            item.Progress = 1;
            item.Outputs.AddRange(result.Files);
            item.Detail = result.Files.Count > 0 ? Savings(item.InputBytes, result.Files.Sum(SizeOf)) : "Done";
            if (request.InputFiles.Count > 0)
            {
                var history = Host.Data.History.Load();
                var per = clock.Elapsed.TotalMilliseconds / request.InputFiles.Count;
                for (var i = 0; i < request.InputFiles.Count; i++)
                    history.Add(new HistoryEntry
                    {
                        Source = request.InputFiles[i],
                        Output = i < result.Files.Count ? result.Files[i] : result.Files.LastOrDefault(),
                        PresetName = tool.Name,
                        Engine = tool.Category,
                        DurationMs = (long)per,
                        InputBytes = SizeOf(request.InputFiles[i]),
                        OutputBytes = i < result.Files.Count ? SizeOf(result.Files[i]) : 0,
                    });
                Host.Data.History.Save(history);
                HistoryChanged?.Invoke();
            }
            QueueChanged?.Invoke();
            if (toast) Finished?.Invoke(new Completed(tool.Name, item.Detail, result.Files, false));
            return result;
        }
        catch (Exception e)
        {
            item.State = e is OperationCanceledException ? WorkState.Cancelled : WorkState.Failed;
            item.Error = e is ToolException ? e.Message : e is OperationCanceledException ? "Cancelled" : $"{e.GetType().Name}: {e.Message}";
            item.Detail = item.Error;
            QueueChanged?.Invoke();
            if (toast) Finished?.Invoke(new Completed($"{tool.Name} didn't finish", item.Error, [], true));
            if (!toast) throw;
            return null;
        }
    }

    // File tools need somewhere to write: next to the first input.
    private static string? DefaultToolFolder(ToolRequest request) =>
        request.InputFiles.Count > 0 ? Path.GetDirectoryName(Path.GetFullPath(request.InputFiles[0])) : null;

    public void NotifyEngine(string message) =>
        Finished?.Invoke(new Completed(message, "Its formats now appear on the ring.", [], false));

    public void ClearFinished()
    {
        foreach (var done in Queue.Where(q => q.State is WorkState.Done or WorkState.Failed or WorkState.Cancelled).ToList())
            Queue.Remove(done);
        QueueChanged?.Invoke();
    }

    public void ClearHistory()
    {
        Host.Data.History.Save(new History());
        HistoryChanged?.Invoke();
    }

    /// <summary>The engines a route from the source to the target would use, e.g. "Pandoc + Ghostscript".</summary>
    public string EngineFor(string source, string target)
    {
        var from = FormatRegistry.FindByPath(source);
        if (from is null) return "";
        var route = Host.Planner.Plan(from.Id, target);
        return route is null ? "" : string.Join(" + ", route.Steps.Select(s => s.Converter.DisplayName).Distinct());
    }

    public static long SizeOf(string path)
    {
        try
        {
            if (File.Exists(path)) return new FileInfo(path).Length;
            if (Directory.Exists(path)) return new DirectoryInfo(path).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return 0;
    }

    public static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    public static string Describe(IReadOnlyList<string> files)
    {
        if (files.Count == 1) return Path.GetFileName(files[0]);
        var exts = files.Select(f => Path.GetExtension(f).TrimStart('.').ToUpperInvariant()).Distinct().ToList();
        return exts.Count == 1 ? $"{files.Count} files (.{exts[0]})" : $"{files.Count} files";
    }

    public static string Savings(long before, long after)
    {
        if (after <= 0) return "Done";
        if (before <= 0) return Ui.Size(after);
        var text = $"{Ui.Size(before)} → {Ui.Size(after)}";
        if (after < before) text += $" · {Math.Round(100.0 * (before - after) / before)}% smaller";
        return text;
    }
}
