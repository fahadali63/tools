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
        new() { Id = "to-pdf", Name = "PDF", TargetFormat = "pdf" },
        new() { Id = "merge-pdf", Name = "Merge PDF", TargetFormat = "pdf", MergeIntoOne = true },
        new() { Id = "to-txt", Name = "TXT", TargetFormat = "txt" },
        new() { Id = "to-html", Name = "HTML", TargetFormat = "html" },
        new() { Id = "to-json", Name = "JSON", TargetFormat = "json" },
        new() { Id = "to-yaml", Name = "YAML", TargetFormat = "yaml" },
        new() { Id = "to-csv", Name = "CSV", TargetFormat = "csv" },
        new() { Id = "to-mp4", Name = "MP4", TargetFormat = "mp4" },
        new() { Id = "to-webm", Name = "WEBM", TargetFormat = "webm" },
        new() { Id = "to-mp3", Name = "MP3", TargetFormat = "mp3" },
        new() { Id = "to-wav", Name = "WAV", TargetFormat = "wav" },
        new() { Id = "zip-all", Name = "Compress (ZIP)", TargetFormat = "zip", MergeIntoOne = true },
        new() { Id = "unpack", Name = "Unpack", TargetFormat = "folder" },
        new() { Id = "to-zip", Name = "ZIP", TargetFormat = "zip" },
        new() { Id = "to-tgz", Name = "TAR.GZ", TargetFormat = "tgz" },
    ];

    public static List<ToolbarProfile> CreateProfiles() =>
    [
        new()
        {
            Id = "images", Name = "Images", Extensions = ["png", "jpg", "jpeg", "webp", "bmp", "gif"],
            PresetIds = ["to-png", "to-jpg", "to-webp", "to-pdf", "merge-pdf", "zip-all"],
        },
        new()
        {
            Id = "pdf", Name = "PDF", Extensions = ["pdf"],
            PresetIds = ["merge-pdf", "to-png", "to-jpg", "to-txt", "zip-all"],
        },
        new()
        {
            Id = "text", Name = "Text and Markdown", Extensions = ["md", "markdown", "txt"],
            PresetIds = ["to-html", "to-txt", "zip-all"],
        },
        new()
        {
            Id = "data", Name = "Data", Extensions = ["json", "yaml", "yml", "csv"],
            PresetIds = ["to-json", "to-yaml", "to-csv", "zip-all"],
        },
        new()
        {
            Id = "media", Name = "Audio and video", Extensions = ["mp4", "m4v", "mkv", "webm", "mov", "avi", "mp3", "wav", "flac", "m4a", "ogg"],
            PresetIds = ["to-mp4", "to-webm", "to-mp3", "to-wav", "zip-all"],
        },
        new()
        {
            Id = "archives", Name = "Archives", Extensions = ["zip", "tar", "tgz", "gz"],
            PresetIds = ["unpack", "to-zip", "to-tgz"],
        },
        new() { Id = "mixed", Name = "Mixed files", IsFallback = true, PresetIds = ["zip-all", "merge-pdf"] },
    ];
}
