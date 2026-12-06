using HaloConvert.Controls;
using Tools.Core.Formats;
using Tools.Core.Presets;

namespace HaloConvert.Services;

/// <summary>What clicking a slice does.</summary>
public abstract record RingChoice(string Label, string Icon)
{
    public IReadOnlyList<RingPreset>? Presets { get; init; }
    public int DefaultPreset { get; init; }
    public string? DimReason { get; init; }
}

/// <summary>Convert to a format; each fan-out preset is a <see cref="Preset"/>.</summary>
public sealed record ConvertChoice(string Label, string Icon, IReadOnlyList<Preset> Variants) : RingChoice(Label, Icon);

/// <summary>Run a tool; each fan-out preset is a set of values. With <see cref="NeedsForm"/>, the tool opens instead.</summary>
public sealed record ActionChoice(string Label, string Icon, string ToolId, IReadOnlyList<IReadOnlyDictionary<string, string>> Variants, bool NeedsForm = false)
    : RingChoice(Label, Icon);

/// <summary>Shows every other target in a list.</summary>
public sealed record MoreChoice(IReadOnlyList<ConvertChoice> Rest) : RingChoice("More", Icons.More);

/// <summary>Builds the front ring (formats) and back ring (actions) for the files the user dropped.</summary>
public sealed class RingBuilder(AppState state)
{
    public const int MaxSlices = 10;

    private static readonly string[] Preference =
    [
        "pdf", "png", "jpg", "webp", "gif", "mp4", "mp3", "docx", "txt", "md", "html", "webm", "mov", "wav", "m4a",
        "flac", "ogg", "mkv", "avi", "epub", "odt", "rtf", "json", "yaml", "csv", "xlsx", "tsv", "bmp", "zip", "tgz", "tar",
    ];

    private static readonly HashSet<string> Lossy = ["jpg", "webp"];

    public IReadOnlyList<RingChoice> Front(IReadOnlyList<string> files)
    {
        var formats = files.Select(FormatRegistry.FindByPath).ToList();
        var known = formats.Where(f => f != null).Select(f => f!.Id).Distinct().ToList();
        var choices = new List<RingChoice>();
        var planner = state.Host.Planner;

        HashSet<string>? targets = null;
        if (formats.All(f => f != null))
            foreach (var id in known)
            {
                var t = planner.TargetsFrom(id).Where(x => FormatRegistry.FindById(x)?.Writable == true).ToHashSet();
                if (known.Count == 1) t.Remove(id);
                targets = targets is null ? t : [.. targets.Intersect(t)];
            }
        targets ??= [];
        // Text from a picture only means something with text recognition; without it the route gives an empty file.
        if (!state.Host.Engines.IsInstalled("tesseract") && formats.Any(f => f?.Category == FormatCategory.Image))
            targets.Remove("txt");

        var ordered = targets.OrderBy(t => Array.IndexOf(Preference, t) is var i && i < 0 ? 999 : i).ThenBy(t => t).ToList();
        var single = ordered.Select(MakeConvert).ToList();

        // Many files to one: a single PDF, or one ZIP.
        var extras = new List<RingChoice>();
        if (files.Count > 1 && (known.All(k => k == "pdf") || targets.Contains("pdf")) && formats.All(f => f != null))
            extras.Add(new ConvertChoice("Merge PDF", Icons.Layers, [new Preset { Name = "Merge PDF", TargetFormat = "pdf", MergeIntoOne = true }]));
        if (known.Count == 1 && FormatRegistry.FindById(known[0])?.Category == FormatCategory.Archive)
            extras.Add(new ConvertChoice("Unpack", Icons.Folder, [new Preset { Name = "Unpack", TargetFormat = FormatRegistry.Folder }]));
        extras.Add(new ConvertChoice(files.Count > 1 ? "ZIP all" : "ZIP", Icons.Archive, [new Preset { Name = "ZIP", TargetFormat = "zip", MergeIntoOne = true }]));
        single.RemoveAll(c => c.Variants[0].TargetFormat == "zip");

        var room = MaxSlices - extras.Count;
        if (single.Count > room)
        {
            choices.AddRange(single.Take(room - 1));
            choices.Add(new MoreChoice(single.Skip(room - 1).ToList()));
        }
        else choices.AddRange(single);
        choices.AddRange(extras);
        return choices;
    }

    public ConvertChoice MakeConvert(string target)
    {
        var name = target.ToUpperInvariant();
        Preset P(string label, int quality = 90, int max = 0) => new()
        {
            Name = label == name ? name : $"{name} {label}", TargetFormat = target, ImageQuality = quality, MaxWidth = max, MaxHeight = max,
        };
        if (Lossy.Contains(target))
        {
            var q = state.Settings.DefaultImageQuality;
            return new ConvertChoice(name, Icons.ForFormat(target),
                [P("Maximum", 100), P("High", 90), P("Balanced", 80), P("Compact", 60)])
            {
                Presets = [new("Maximum", "Q 100"), new("High", "Q 90"), new("Balanced", "Q 80"), new("Compact", "Q 60")],
                DefaultPreset = q >= 95 ? 0 : q >= 85 ? 1 : q >= 70 ? 2 : 3,
            };
        }
        if (target == "png")
            return new ConvertChoice(name, Icons.ForFormat(target), [P(name), P("1920 px", 90, 1920), P("1080 px", 90, 1080)])
            {
                Presets = [new("Original", "Full size"), new("1920 px", "Long edge"), new("1080 px", "Long edge")],
            };
        return new ConvertChoice(name, Icons.ForFormat(target), [P(name)]);
    }

    private static IReadOnlyDictionary<string, string> V(params (string K, string V)[] values) => values.ToDictionary(v => v.K, v => v.V);
    private static readonly IReadOnlyList<IReadOnlyDictionary<string, string>> Defaults = [V()];

    public IReadOnlyList<RingChoice> Back(IReadOnlyList<string> files)
    {
        var cats = files.Select(f => FormatRegistry.FindByPath(f)).Select(f => f?.Id == "pdf" ? "pdf" : f?.Category.ToString() ?? "Other").Distinct().ToList();
        var cat = cats.Count == 1 ? cats[0] : "Other";
        var media = state.Host.Engines.IsInstalled("ffmpeg") ? null : "Needs FFmpeg (Engines)";
        var many = files.Count > 1;

        List<RingChoice> list = cat switch
        {
            "Image" =>
            [
                new ActionChoice("Resize", Icons.Shrink, "image-resize", [V(("percent", "50")), V(("width", "1920"), ("height", "1920")), V(("width", "1080"), ("height", "1080")), V(("width", "1080"), ("height", "1080"), ("mode", "fill"))])
                { Presets = [new("@1x", "50%"), new("1920 px", "Long edge"), new("1080 px", "Long edge"), new("Square", "1:1 crop")], DefaultPreset = 1 },
                new ActionChoice("Compress", Icons.Gauge, "image-compress", [V(("quality", "85")), V(("quality", "70")), V(("quality", "50"))])
                { Presets = [new("Light", "Q 85"), new("Balanced", "Q 70"), new("Small", "Q 50")], DefaultPreset = 1 },
                new ActionChoice("Strip EXIF", Icons.EyeOff, "exif-remover", Defaults),
                new ActionChoice("Rotate", Icons.Rotate, "image-rotate", [V(("degrees", "90")), V(("degrees", "180")), V(("degrees", "270"))])
                { Presets = [new("Right", "90°"), new("Flip", "180°"), new("Left", "90°")] },
                new ActionChoice("Mono", Icons.Contrast, "grayscale-image", Defaults),
                new ActionChoice("Crop", Icons.Crop, "image-crop", Defaults, NeedsForm: true),
                new ActionChoice("Stamp", Icons.Stamp, "image-watermark", Defaults, NeedsForm: true),
                new ActionChoice("Icon", Icons.Grid, "image-to-ico", Defaults),
            ],
            "pdf" =>
            [
                many ? new ActionChoice("Merge", Icons.Layers, "pdf-merge", Defaults) : new ActionChoice("Split", Icons.Scissors, "pdf-split", Defaults, NeedsForm: true),
                new ActionChoice("Compress", Icons.Gauge, "pdf-compress", [V(("level", "light")), V(("level", "strong")), V(("level", "extreme"))])
                { Presets = [new("Light"), new("Strong"), new("Extreme")] },
                new ActionChoice("Rotate", Icons.Rotate, "pdf-rotate", [V(("degrees", "90")), V(("degrees", "180")), V(("degrees", "270"))])
                { Presets = [new("Right", "90°"), new("Flip", "180°"), new("Left", "90°")] },
                new ActionChoice("Numbers", Icons.Hash, "pdf-page-numbers", Defaults),
                new ActionChoice("Protect", Icons.Lock, "pdf-protect", Defaults, NeedsForm: true),
                new ActionChoice("Unlock", Icons.Shield, "pdf-unlock", Defaults, NeedsForm: true),
                new ActionChoice("Stamp", Icons.Stamp, "pdf-watermark", Defaults, NeedsForm: true),
                new ActionChoice("Images", Icons.Image, "pdf-to-png", Defaults),
                new ActionChoice("Info", Icons.Info, "pdf-inspector", Defaults),
            ],
            "Video" =>
            [
                new ActionChoice("Compress", Icons.Gauge, "video-compress", [V(("level", "light")), V(("level", "strong")), V(("level", "strong"), ("maxHeight", "720"))])
                { Presets = [new("Light"), new("Strong"), new("720p", "Strong")], DimReason = media },
                new ActionChoice("Trim", Icons.Scissors, "video-trim", Defaults, NeedsForm: true) { DimReason = media },
                new ActionChoice("GIF", Icons.Gif, "video-to-gif", Defaults) { DimReason = media },
                new ActionChoice("Mute", Icons.Mute, "mute-video", Defaults) { DimReason = media },
                new ActionChoice("Audio", Icons.Music, "extract-audio", Defaults) { DimReason = media },
                new ActionChoice("Rotate", Icons.Rotate, "video-rotate", [V(("degrees", "90")), V(("degrees", "180")), V(("degrees", "270"))])
                { Presets = [new("Right", "90°"), new("Flip", "180°"), new("Left", "90°")], DimReason = media },
                new ActionChoice("Frames", Icons.Grid, "video-thumbnails", Defaults) { DimReason = media },
                new ActionChoice("Info", Icons.Info, "video-inspector", Defaults) { DimReason = media },
            ],
            "Audio" =>
            [
                new ActionChoice("Trim", Icons.Scissors, "audio-trimmer", Defaults, NeedsForm: true) { DimReason = media },
                new ActionChoice("Normalize", Icons.Wave, "normalize-audio", Defaults) { DimReason = media },
                new ActionChoice("Louder", Icons.Volume, "audio-volume", [V(("percent", "125")), V(("percent", "150")), V(("percent", "200"))])
                { Presets = [new("+25%"), new("+50%"), new("Double")], DimReason = media },
                new ActionChoice("Fade", Icons.Sparkles, "audio-fade", Defaults) { DimReason = media },
                new ActionChoice("Mono", Icons.Contrast, "stereo-to-mono", Defaults) { DimReason = media },
                new ActionChoice("Speed", Icons.Play, "audio-speed", [V(("factor", "0.75")), V(("factor", "1.25")), V(("factor", "1.5"))])
                { Presets = [new("0.75×"), new("1.25×"), new("1.5×")], DefaultPreset = 1, DimReason = media },
                new ActionChoice("Silence", Icons.Mute, "remove-silence", Defaults) { DimReason = media },
                new ActionChoice("Waveform", Icons.Image, "audio-waveform", Defaults) { DimReason = media },
            ],
            _ =>
            [
                new ActionChoice("Info", Icons.Info, "file-inspector", Defaults),
                new ActionChoice("Type", Icons.Search, "file-type-detector", Defaults),
                new ActionChoice("Rename", Icons.Text, "batch-rename", Defaults, NeedsForm: true),
                new ActionChoice("Hex", Icons.Hash, "hex-viewer", Defaults),
            ],
        };
        return list.Where(c => c is not ActionChoice a || state.Host.Tools.Find(a.ToolId) != null).ToList();
    }

    public static RingSlice ToSlice(RingChoice c) =>
        new(c.Label, c.Label, c.Icon, c.Presets, c.DefaultPreset, c.DimReason != null, c.DimReason);
}
