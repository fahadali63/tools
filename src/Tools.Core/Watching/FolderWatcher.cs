using System.Collections.Concurrent;
using Tools.Core.Conversion;
using Tools.Core.Formats;
using Tools.Core.Presets;

namespace Tools.Core.Watching;

/// <summary>A folder to watch and the preset its new files go through.</summary>
public sealed class WatchRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Folder { get; set; } = "";
    public string PresetId { get; set; } = "";
    public bool IncludeSubfolders { get; set; }
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Converts files that arrive in a folder. A file is taken only once it has stopped changing and can be opened
/// without sharing, so downloads and copies in progress are left alone. Links, temporary files, unknown formats,
/// files already in the target format and the watcher's own results are ignored.
/// </summary>
public sealed class FolderWatcher : IDisposable
{
    private static readonly string[] TempSuffixes = [".tmp", ".part", ".crdownload", ".download", ".partial", "~"];

    private readonly WatchRule _rule;
    private readonly Func<string, bool> _wanted;
    private readonly Action<string> _found;
    private readonly TimeSpan _settle;
    private readonly FileSystemWatcher _watcher;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _ownOutputs = new(StringComparer.OrdinalIgnoreCase);
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Hands files that arrive to <paramref name="queue"/>.</summary>
    public FolderWatcher(WatchRule rule, Preset preset, JobQueue queue, TimeSpan? settle = null)
        // A result in the target format next to its source would otherwise come round again.
        : this(rule, path => FormatRegistry.FindByPath(path) is { } format && format.Id != preset.TargetFormat, settle) =>
        _found = path =>
        {
            var job = queue.Enqueue([path], preset);
            JobStarted?.Invoke(job);
            _ = job.Completion.ContinueWith(_ =>
            {
                foreach (var output in job.Results.SelectMany(r => r.Outputs))
                    _ownOutputs[output] = 0;
            }, TaskScheduler.Default);
        };

    /// <summary>Only reports the files that arrive, through <see cref="Found"/>.</summary>
    public FolderWatcher(WatchRule rule, Func<string, bool> wanted, TimeSpan? settle = null)
    {
        _rule = rule;
        _wanted = wanted;
        _found = path => Found?.Invoke(path);
        _settle = settle ?? TimeSpan.FromSeconds(2);
        _watcher = new FileSystemWatcher(rule.Folder)
        {
            IncludeSubdirectories = rule.IncludeSubfolders,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.LastWrite,
        };
        _watcher.Created += (_, e) => Schedule(e.FullPath);
        _watcher.Changed += (_, e) => Schedule(e.FullPath);
        _watcher.Renamed += (_, e) => Schedule(e.FullPath);
    }

    /// <summary>Raised when a file was handed to the queue.</summary>
    public event Action<ConversionJob>? JobStarted;

    /// <summary>Raised when a wanted file has settled.</summary>
    public event Action<string>? Found;

    public void Start(bool convertExisting = false)
    {
        _watcher.EnableRaisingEvents = true;
        if (convertExisting)
            foreach (var file in Directory.EnumerateFiles(_rule.Folder, "*",
                         _rule.IncludeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
                Schedule(file);
    }

    private void Schedule(string path)
    {
        if (_stop.IsCancellationRequested || !Wanted(path)) return;
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        if (_pending.AddOrUpdate(path, cts, (_, old) => { old.Cancel(); return cts; }) != cts) return;
        _ = CheckLaterAsync(path, cts);
    }

    private bool Wanted(string path)
    {
        var name = Path.GetFileName(path);
        if (name.StartsWith('.') || name.StartsWith("~$", StringComparison.Ordinal)) return false;
        if (TempSuffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase))) return false;
        if (_ownOutputs.ContainsKey(path)) return false;
        return _wanted(path);
    }

    private async Task CheckLaterAsync(string path, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(_settle, cts.Token);
            if (!await IsSettledAsync(path, cts.Token)) return;
            _found(path);
        }
        catch (OperationCanceledException) { }
        finally
        {
            _pending.TryRemove(new KeyValuePair<string, CancellationTokenSource>(path, cts));
            cts.Dispose();
        }
    }

    private static async Task<bool> IsSettledAsync(string path, CancellationToken ct)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.LinkTarget is not null) return false;
        var size = info.Length;
        var time = info.LastWriteTimeUtc;
        await Task.Delay(300, ct);
        info.Refresh();
        if (!info.Exists || info.Length != size || info.LastWriteTimeUtc != time || size == 0) return false;
        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _watcher.Dispose();
        _stop.Dispose();
    }
}
