namespace Tools.Core.Presets;

/// <summary>One donut slice or button: a target format plus the options it converts with.</summary>
public sealed class Preset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "";
    public string TargetFormat { get; set; } = "";

    /// <summary>Quality for lossy images, 1 to 100.</summary>
    public int ImageQuality { get; set; } = 90;

    /// <summary>Where results go. Null means next to the source file.</summary>
    public string? OutputFolder { get; set; }
}
