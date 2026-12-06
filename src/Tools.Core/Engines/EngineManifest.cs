using System.Text.Json;

namespace Tools.Core.Engines;

/// <summary>One downloadable build of an optional engine for one platform.</summary>
public sealed class EngineDownload
{
    public string Url { get; set; } = "";

    /// <summary>Hex SHA-256 of the downloaded file. An entry without one is never installed.</summary>
    public string Sha256 { get; set; } = "";

    public long SizeBytes { get; set; }

    /// <summary>Where the program is inside the archive or install folder, e.g. "bin/ffmpeg.exe".</summary>
    public string Executable { get; set; } = "";

    /// <summary>"zip" (unpacked by the app), "msi" (extracted with an administrative install) or "exe" (a silent installer).</summary>
    public string Kind { get; set; } = "zip";

    /// <summary>For "exe": the silent-install arguments; {dir} is replaced by the target folder.</summary>
    public string Arguments { get; set; } = "";

    /// <summary>
    /// For an installer that ignores {dir} and always picks its own folder: the folders it may use, with
    /// environment variables such as %ProgramFiles%. The first one holding the program is recorded.
    /// </summary>
    public List<string> InstallsTo { get; set; } = [];
}

public sealed class EngineEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string License { get; set; } = "";
    public string Description { get; set; } = "";

    /// <summary>Downloads by platform key (see <see cref="EnginePlatform.Current"/>), e.g. "win-x64".</summary>
    public Dictionary<string, EngineDownload> Downloads { get; set; } = [];
}

/// <summary>The list of engines the app can offer. Shipped with the app, so adding an engine needs no code change.</summary>
public sealed class EngineManifest
{
    public List<EngineEntry> Engines { get; set; } = [];

    public EngineEntry? Find(string id) => Engines.FirstOrDefault(e => e.Id == id);

    public static EngineManifest Parse(string json) =>
        JsonSerializer.Deserialize<EngineManifest>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
        ?? new EngineManifest();
}

public static class EnginePlatform
{
    /// <summary>"win-x64", "win-arm64", "linux-x64", "android-arm64" and so on.</summary>
    public static string Current
    {
        get
        {
            var os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsAndroid() ? "android"
                : OperatingSystem.IsMacOS() ? "osx" : "linux";
            var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
            return $"{os}-{arch}";
        }
    }
}
