namespace Tools.Core.Profiles;

/// <summary>A donut layout for one family of source files (images, documents, ...).</summary>
public sealed class ToolbarProfile
{
    public const int MaxSlices = 12;

    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";

    /// <summary>Source extensions (no dot). For a mixed profile: the extensions a mixed selection must stay within; empty means any.</summary>
    public List<string> Extensions { get; set; } = [];

    /// <summary>A "mixed files" profile, used when the files span several normal profiles.</summary>
    public bool IsFallback { get; set; }

    /// <summary>Preset ids in donut order, clockwise from 12 o'clock. Front face.</summary>
    public List<string> PresetIds { get; set; } = [];

    /// <summary>Preset ids of the back face (flip with a key). Empty means the donut doesn't flip.</summary>
    public List<string> BackPresetIds { get; set; } = [];
}
