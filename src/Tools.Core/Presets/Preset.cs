namespace Tools.Core.Presets;

/// <summary>One donut slice or button: a target format plus the options it converts with.</summary>
public sealed class Preset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";

    /// <summary>A format id, or "folder" to unpack archives.</summary>
    public string TargetFormat { get; set; } = "";

    /// <summary>Quality for lossy images, 1 to 100.</summary>
    public int ImageQuality { get; set; } = 90;

    /// <summary>Largest picture size in pixels; 0 keeps the size.</summary>
    public int MaxWidth { get; set; }

    public int MaxHeight { get; set; }

    /// <summary>Pages of a PDF source, like "1-3,5". Empty means every page.</summary>
    public string Pages { get; set; } = "";

    /// <summary>
    /// All dropped files become one result: one PDF (each file converted to PDF, then joined in order) or one archive
    /// (the files packed as they are).
    /// </summary>
    public bool MergeIntoOne { get; set; }

    /// <summary>Where results go. Null means next to the source file.</summary>
    public string? OutputFolder { get; set; }
}
