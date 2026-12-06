using System.Threading.Channels;
using Tools.Core.Formats;
using Tools.Core.Presets;

namespace Tools.Core.Conversion;

public enum JobState { Queued, Running, Completed, Failed, Cancelled }

/// <summary>One drop: the files, the preset, and what happened to each file.</summary>
public sealed class ConversionJob
{
    private readonly List<ConversionResult> _results = [];
    private readonly Lock _lock = new();
    private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal readonly CancellationTokenSource Cts = new();

    internal ConversionJob(IReadOnlyList<string> sources, Preset preset)
    {
        Sources = sources;
        Preset = preset;
    }

    public string Id { get; } = Guid.NewGuid().ToString("N")[..12];
    public IReadOnlyList<string> Sources { get; }
    public Preset Preset { get; }
    public JobState State { get; internal set; } = JobState.Queued;

    /// <summary>0 to 1, by files finished.</summary>
    public double Progress { get; internal set; }

    /// <summary>Completes when the job reaches a final state.</summary>
    public Task Completion => _done.Task;

    public IReadOnlyList<ConversionResult> Results
    {
        get { lock (_lock) return _results.ToList(); }
    }

    public void Cancel() => Cts.Cancel();

    internal void AddResult(ConversionResult result)
    {
        lock (_lock) _results.Add(result);
    }

    internal void Finish() => _done.TrySetResult();
}

/// <summary>
/// Runs jobs on a few background workers. A job's files are converted one after the other, in the order given.
/// Merge, pack and unpack jobs use <see cref="IJobTools"/>.
/// </summary>
public sealed class JobQueue : IAsyncDisposable
{
    private volatile ConversionService _service;
    private readonly IJobTools? _tools;

    /// <summary>The conversion service new jobs use; replace it after engines are installed or removed.</summary>
    public ConversionService Service
    {
        get => _service;
        set => _service = value;
    }
    private readonly Channel<ConversionJob> _channel = Channel.CreateUnbounded<ConversionJob>();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly List<Task> _workers = [];

    public JobQueue(ConversionService service, int parallelJobs = 2, IJobTools? tools = null)
    {
        _service = service;
        _tools = tools;
        for (var i = 0; i < Math.Max(1, parallelJobs); i++)
            _workers.Add(Task.Run(WorkAsync));
    }

    /// <summary>Raised on a background thread whenever a job's state or progress changes.</summary>
    public event EventHandler<ConversionJob>? JobUpdated;

    /// <summary>Raised on a background thread once when a job reaches a final state.</summary>
    public event EventHandler<ConversionJob>? JobFinished;

    public ConversionJob Enqueue(IReadOnlyList<string> sources, Preset preset)
    {
        var job = new ConversionJob(sources, preset);
        _channel.Writer.TryWrite(job);
        JobUpdated?.Invoke(this, job);
        return job;
    }

    private async Task WorkAsync()
    {
        try
        {
            await foreach (var job in _channel.Reader.ReadAllAsync(_shutdown.Token))
                await RunAsync(job);
        }
        catch (OperationCanceledException) { }
    }

    private static ConversionOptions OptionsOf(Preset preset) => new()
    {
        ImageQuality = preset.ImageQuality,
        Pages = string.IsNullOrWhiteSpace(preset.Pages) ? null : preset.Pages,
        MaxWidth = preset.MaxWidth,
        MaxHeight = preset.MaxHeight,
    };

    private async Task RunAsync(ConversionJob job)
    {
        var token = job.Cts.Token;
        job.State = JobState.Running;
        JobUpdated?.Invoke(this, job);

        if (!token.IsCancellationRequested)
        {
            var preset = job.Preset;
            var target = FormatRegistry.FindById(preset.TargetFormat);
            if (preset.TargetFormat == FormatRegistry.Folder)
                await PerFileAsync(job, source => Task.Run(() => Unpack(source, preset, token), token), token);
            else if (preset.MergeIntoOne && target?.Category == FormatCategory.Archive)
                job.AddResult(await Task.Run(() => PackAll(job, target), token).ConfigureAwait(false));
            else if (preset.MergeIntoOne && target?.Id == "pdf" && job.Sources.Count > 1)
                job.AddResult(await MergePdfAsync(job, token));
            else
                await PerFileAsync(job, source => _service.ConvertAsync(source, preset.TargetFormat, preset.OutputFolder, OptionsOf(preset), token), token);
        }

        var failed = job.Results.Any(r => !r.Succeeded);
        job.Progress = 1;
        job.State = token.IsCancellationRequested || _shutdown.IsCancellationRequested ? JobState.Cancelled
            : failed ? JobState.Failed : JobState.Completed;
        JobUpdated?.Invoke(this, job);
        JobFinished?.Invoke(this, job);
        job.Finish();
    }

    private async Task PerFileAsync(ConversionJob job, Func<string, Task<ConversionResult>> run, CancellationToken token)
    {
        for (var i = 0; i < job.Sources.Count; i++)
        {
            if (token.IsCancellationRequested || _shutdown.IsCancellationRequested) break;
            ConversionResult result;
            try { result = await run(job.Sources[i]); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { result = ConversionResult.Fail(job.Sources[i], ex.Message); }
            job.AddResult(result);
            job.Progress = (i + 1) / (double)job.Sources.Count;
            JobUpdated?.Invoke(this, job);
        }
    }

    private ConversionResult Unpack(string source, Preset preset, CancellationToken token)
    {
        if (_tools is null) return ConversionResult.Fail(source, "Unpacking isn't available.");
        var folder = OutputPathResolver.ResolveFolder(source, preset.OutputFolder);
        try
        {
            _tools.Extract(source, folder, token);
            return new(source, [folder], null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            TryDeleteFolder(folder);
            return ConversionResult.Fail(source, ex.Message);
        }
        catch (OperationCanceledException)
        {
            TryDeleteFolder(folder);
            throw;
        }
    }

    private ConversionResult PackAll(ConversionJob job, FileFormat target)
    {
        var first = job.Sources[0];
        if (_tools is null) return ConversionResult.Fail(first, "Packing isn't available.");
        var name = job.Sources.Count == 1 ? Path.GetFileName(first) : "Archive";
        var output = OutputPathResolver.Named(first, name, target.Extensions[0], job.Preset.OutputFolder);
        try
        {
            if (job.Preset.OutputFolder is { } folder) Directory.CreateDirectory(folder);
            _tools.Pack(job.Sources, output, target.Id, job.Cts.Token);
            return new(first, [output], null);
        }
        catch (Exception ex)
        {
            TryDelete(output);
            return ex is OperationCanceledException ? ConversionResult.Fail(first, "Cancelled.") : ConversionResult.Fail(first, ex.Message);
        }
    }

    private async Task<ConversionResult> MergePdfAsync(ConversionJob job, CancellationToken token)
    {
        var first = job.Sources[0];
        if (_tools is null) return ConversionResult.Fail(first, "Merging isn't available.");
        var work = Path.Combine(Path.GetTempPath(), "tools-work", "merge-" + job.Id);
        Directory.CreateDirectory(work);
        try
        {
            var pdfs = new List<string>();
            for (var i = 0; i < job.Sources.Count; i++)
            {
                var source = job.Sources[i];
                if (FormatRegistry.FindByPath(source)?.Id == "pdf")
                    pdfs.Add(source);
                else
                {
                    var converted = await _service.ConvertAsync(source, "pdf", work, OptionsOf(job.Preset), token);
                    if (!converted.Succeeded)
                        return ConversionResult.Fail(source, $"{Path.GetFileName(source)}: {converted.Error}");
                    pdfs.Add(converted.Output!);
                }
                job.Progress = 0.9 * (i + 1) / job.Sources.Count;
                JobUpdated?.Invoke(this, job);
            }

            var output = OutputPathResolver.Named(first, FormatRegistry.NameWithoutExtension(first) + "_merged", "pdf", job.Preset.OutputFolder);
            if (job.Preset.OutputFolder is { } folder) Directory.CreateDirectory(folder);
            try
            {
                await Task.Run(() => _tools.MergePdfs(pdfs, output, token), token);
            }
            catch
            {
                TryDelete(output);
                throw;
            }
            return new(first, [output], null);
        }
        catch (OperationCanceledException)
        {
            return ConversionResult.Fail(first, "Cancelled.");
        }
        catch (Exception ex)
        {
            return ConversionResult.Fail(first, ex.Message);
        }
        finally
        {
            TryDeleteFolder(work);
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }

    private static void TryDeleteFolder(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch (IOException) { }
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        await _shutdown.CancelAsync();
        await Task.WhenAll(_workers);
        _shutdown.Dispose();
    }
}
