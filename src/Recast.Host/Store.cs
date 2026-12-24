using Tools.Core.Storage;

namespace Recast.Host;

/// <summary>A folder whose new files convert by themselves.</summary>
public sealed class FolderRule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Folder { get; set; } = "";
    /// <summary>An extension like "heic", or a kind like "*image".</summary>
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string ToLabel { get; set; } = "";
    public int Option { get; set; }
    public bool On { get; set; } = true;
    public int Done { get; set; }
}

/// <summary>What the native app remembers beyond the interface's own settings.</summary>
public sealed class HostSettings
{
    /// <summary>Null saves next to the original.</summary>
    public string? OutputFolder { get; set; }
    /// <summary>The folder used last, kept while saving next to the original is on.</summary>
    public string? LastFolder { get; set; }
    public bool EdgeTray { get; set; } = true;
    public bool Hotkey { get; set; } = true;
    public List<FolderRule> Rules { get; set; } = [];
}

/// <summary>Loads once, saves on every change.</summary>
public sealed class HostStore
{
    private readonly JsonStore<HostSettings> _file;
    private readonly Lock _lock = new();
    private readonly HostSettings _value;

    public HostStore(string folder, string? earlierOutputFolder)
    {
        _file = new(Path.Combine(folder, "recast.json"), () => new HostSettings { OutputFolder = earlierOutputFolder, LastFolder = earlierOutputFolder });
        _value = _file.Load();
    }

    public T Read<T>(Func<HostSettings, T> read) { lock (_lock) return read(_value); }
    public void Change(Action<HostSettings> change) { lock (_lock) { change(_value); _file.Save(_value); } }
}
