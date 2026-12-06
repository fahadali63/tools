using Tools.Core.Presets;
using Tools.Core.Profiles;

namespace Tools.Core.Storage;

public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>Engine ids in preferred order; earlier engines win ties.</summary>
    public List<string> EnginePriority { get; set; } = [];

    /// <summary>Default folder for results. Null means next to the source file.</summary>
    public string? OutputFolder { get; set; }

    public int MaxParallelJobs { get; set; } = 2;

    /// <summary>The app's first-run setup has been finished or skipped.</summary>
    public bool OnboardingDone { get; set; }

    /// <summary>Open the result's folder when a conversion finishes.</summary>
    public bool RevealWhenDone { get; set; }

    /// <summary>The quality slice picked when a lossy image format is clicked without choosing a fan-out preset.</summary>
    public int DefaultImageQuality { get; set; } = 85;

    public List<Watching.WatchRule> WatchRules { get; set; } = [];
}

public sealed class HistoryEntry
{
    public DateTimeOffset Time { get; set; } = DateTimeOffset.Now;
    public string Source { get; set; } = "";
    public string? Output { get; set; }
    public string? Error { get; set; }
    public string PresetName { get; set; } = "";
    /// <summary>What did the work, e.g. "FFmpeg" or "Pandoc + Ghostscript". Empty in older entries.</summary>
    public string Engine { get; set; } = "";
    public long DurationMs { get; set; }
    public long InputBytes { get; set; }
    public long OutputBytes { get; set; }
}

public sealed class History
{
    public const int MaxEntries = 500;
    public List<HistoryEntry> Entries { get; set; } = [];

    public void Add(HistoryEntry entry)
    {
        Entries.Insert(0, entry);
        if (Entries.Count > MaxEntries)
            Entries.RemoveRange(MaxEntries, Entries.Count - MaxEntries);
    }
}

/// <summary>All user data under one folder: settings, presets, profiles, history. Pass a different folder for portable mode.</summary>
public sealed class UserDataStore(string folder)
{
    public string Folder { get; } = folder;

    public JsonStore<AppSettings> Settings { get; } = new(System.IO.Path.Combine(folder, "settings.json"), () => new());
    public JsonStore<List<Preset>> Presets { get; } = new(System.IO.Path.Combine(folder, "presets.json"), BuiltInData.CreatePresets);
    public JsonStore<List<ToolbarProfile>> Profiles { get; } = new(System.IO.Path.Combine(folder, "profiles.json"), BuiltInData.CreateProfiles);
    public JsonStore<History> History { get; } = new(System.IO.Path.Combine(folder, "history.json"), () => new());

    /// <summary>The usual per-user folder: %APPDATA% on Windows, app-private storage elsewhere.</summary>
    public static string DefaultFolder(string appName) =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), appName);
}
