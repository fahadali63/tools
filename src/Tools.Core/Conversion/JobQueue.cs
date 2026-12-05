using System.Threading.Channels;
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

/// <summary>Runs jobs on a few background workers. A job's files are converted one after the other, in the order given.</summary>
public sealed class JobQueue : IAsyncDisposable
{
    private readonly ConversionService _service;
    private readonly Channel<ConversionJob> _channel = Channel.CreateUnbounded<ConversionJob>();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly List<Task> _workers = [];

    public JobQueue(ConversionService service, int parallelJobs = 2)
    {
        _service = service;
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

    private async Task RunAsync(ConversionJob job)
    {
        var token = job.Cts.Token;
        job.State = JobState.Running;
        JobUpdated?.Invoke(this, job);

        var options = new ConversionOptions { ImageQuality = job.Preset.ImageQuality };
        var failed = false;
        for (var i = 0; i < job.Sources.Count; i++)
        {
            if (token.IsCancellationRequested || _shutdown.IsCancellationRequested) break;
            var result = await _service.ConvertAsync(job.Sources[i], job.Preset.TargetFormat, job.Preset.OutputFolder, options, token);
            job.AddResult(result);
            failed |= !result.Succeeded;
            job.Progress = (i + 1) / (double)job.Sources.Count;
            JobUpdated?.Invoke(this, job);
        }

        job.State = token.IsCancellationRequested || _shutdown.IsCancellationRequested ? JobState.Cancelled
            : failed ? JobState.Failed : JobState.Completed;
        JobUpdated?.Invoke(this, job);
        JobFinished?.Invoke(this, job);
        job.Finish();
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Writer.TryComplete();
        await _shutdown.CancelAsync();
        await Task.WhenAll(_workers);
        _shutdown.Dispose();
    }
}
