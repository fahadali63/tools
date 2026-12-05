using Tools.Core.Profiles;

namespace Tools.Core.Presets;

/// <summary>What a fresh install starts with. Grows as engines are added.</summary>
public static class BuiltInData
{
    public static List<Preset> CreatePresets() =>
    [
        new() { Id = "to-png", Name = "PNG", TargetFormat = "png" },
        new() { Id = "to-jpg", Name = "JPG", TargetFormat = "jpg" },
        new() { Id = "to-webp", Name = "WEBP", TargetFormat = "webp" },
    ];

    public static List<ToolbarProfile> CreateProfiles() =>
    [
        new()
        {
            Id = "images", Name = "Images",
            Extensions = ["png", "jpg", "jpeg", "webp", "bmp", "gif"],
            PresetIds = ["to-png", "to-jpg", "to-webp"],
        },
        new() { Id = "mixed", Name = "Mixed files", IsFallback = true, PresetIds = ["to-png", "to-jpg", "to-webp"] },
    ];
}
