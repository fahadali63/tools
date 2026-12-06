using Tools.Core.Toolkit;
using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Core.Storage;

namespace Tools.Engines;

/// <summary>
/// Everything the app and the command line share, wired together once: user data, optional engines, the planner,
/// conversion and the job queue. Nothing here talks to the network except <see cref="CreateInstaller"/>.
/// </summary>
public sealed class ToolsHost : IAsyncDisposable
{
    public const string AppName = "Tools";

    private ToolsHost(string dataFolder)
    {
        Data = new UserDataStore(dataFolder);
        Engines = new EngineStore(Path.Combine(dataFolder, "engines"));
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "engines.json");
        Manifest = File.Exists(manifestPath) ? EngineManifest.Parse(File.ReadAllText(manifestPath)) : new EngineManifest();
        Reload();
        Queue = new JobQueue(Service, Math.Max(1, Data.Settings.Load().MaxParallelJobs), EngineRegistry.CreateJobTools());
    }

    public UserDataStore Data { get; }
    public EngineStore Engines { get; }
    public EngineManifest Manifest { get; }
    public IReadOnlyList<IConverter> Converters { get; private set; } = [];
    public RoutePlanner Planner { get; private set; } = null!;
    public ConversionService Service { get; private set; } = null!;
    public ToolCatalog Tools { get; private set; } = null!;
    public JobQueue Queue { get; } = null!;

    /// <summary>Creates the host on <paramref name="dataFolder"/>, or the usual per-user folder.</summary>
    public static ToolsHost Create(string? dataFolder = null) =>
        new(dataFolder ?? UserDataStore.DefaultFolder(AppName));

    /// <summary>Re-reads which engines are installed (after an install or removal).</summary>
    public void Reload()
    {
        Converters = EngineRegistry.CreateAll(Engines);
        Planner = new RoutePlanner(Converters);
        Service = new ConversionService(Planner);
        Tools = EngineRegistry.CreateTools(Engines);
        if (Queue is { } queue) queue.Service = Service;
    }

    public EngineInstaller CreateInstaller(HttpClient http) => new(http, Engines);

    public ValueTask DisposeAsync() => Queue.DisposeAsync();
}
