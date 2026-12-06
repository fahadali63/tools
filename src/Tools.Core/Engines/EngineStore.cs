using System.Text.Json;

namespace Tools.Core.Engines;

/// <summary>Where optional engines live on this device, and which are installed. Everything stays under one folder.</summary>
public sealed class EngineStore(string root)
{
    private sealed class Marker
    {
        public string Version { get; set; } = "";
        public string Executable { get; set; } = "";
    }

    public string Root { get; } = root;

    public string FolderOf(string id) => Path.Combine(Root, id);

    public bool IsInstalled(string id) => ExecutablePath(id) is not null;

    public string? InstalledVersion(string id) => ReadMarker(id)?.Version;

    /// <summary>The full path of the engine's program, or null when it isn't installed (or was damaged).</summary>
    public string? ExecutablePath(string id)
    {
        var marker = ReadMarker(id);
        if (marker is null) return null;
        var full = Path.GetFullPath(Path.Combine(FolderOf(id), marker.Executable));
        return File.Exists(full) ? full : null;
    }

    internal void WriteMarker(string id, string version, string executable) =>
        File.WriteAllText(Path.Combine(FolderOf(id), "installed.json"),
            JsonSerializer.Serialize(new Marker { Version = version, Executable = executable }));

    public void Remove(string id)
    {
        var folder = FolderOf(id);
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    private Marker? ReadMarker(string id)
    {
        var path = Path.Combine(FolderOf(id), "installed.json");
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<Marker>(File.ReadAllText(path)); }
        catch (JsonException) { return null; }
    }
}
