using Tools.Core.Conversion;
using Tools.Core.Formats;
using Tools.Core.Presets;
using Tools.Core.Toolkit;
using Tools.Engines;

namespace Recast.Host;

public sealed record Option(string Label, string? Detail = null);
public sealed record Field(string Key, string Label, string Kind, IReadOnlyList<string>? Options = null, string? Placeholder = null, string? Initial = null);

/// <summary>One thing that can be done with the dropped files. Mirrors Target in web/src/core/types.ts.</summary>
public sealed record Target(string Id, string Kind, string Label)
{
    public string? Hint { get; init; }
    public string? Category { get; init; }
    public string? Icon { get; init; }
    public string? Ext { get; init; }
    public IReadOnlyList<Option>? Options { get; init; }
    public int? DefaultOption { get; init; }
    public IReadOnlyList<Field>? Fields { get; init; }
    public string? Submit { get; init; }
    public bool? Batch { get; init; }
    public string? Blocked { get; init; }
    public string? Engine { get; init; }
}

public sealed record Plan(IReadOnlyList<Target> Formats, IReadOnlyList<Target> Actions);

/// <summary>What a chosen target runs: a conversion preset or a tool with values.</summary>
public abstract record Work;
public sealed record ConvertWork(Preset Preset) : Work;
public sealed record ToolWork(ITool Tool, IReadOnlyDictionary<string, string> Values) : Work;

/// <summary>Works out what the engines on this device can do with a set of files, from their names.</summary>
public sealed class Planning(ToolsHost host)
{
    /// <summary>Quality for JPG and WEBP picked when nothing else is chosen.</summary>
    public int Quality { get; set; } = 90;

    private static readonly string[] Preference =
    [
        "pdf", "png", "jpg", "webp", "mp4", "mp3", "docx", "txt", "md", "html", "webm", "mov", "wav", "m4a", "flac", "ogg", "mkv", "avi",
        "epub", "odt", "rtf", "xlsx", "csv", "json", "yaml", "tsv", "ods", "pptx", "odp", "bmp", "tgz", "tar",
    ];

    private static readonly Dictionary<string, string> Hints = new()
    {
        ["docx"] = "Word", ["pptx"] = "PowerPoint", ["odt"] = "OpenDocument", ["ods"] = "OpenDocument", ["odp"] = "OpenDocument", ["rtf"] = "Rich text",
        ["epub"] = "E-book", ["avi"] = "Older players", ["tar"] = "Packed", ["tgz"] = "Packed", ["pdf"] = "Printable", ["txt"] = "Plain text", ["html"] = "Web page",
        ["md"] = "Markdown", ["xlsx"] = "Spreadsheet", ["csv"] = "Plain table", ["jpg"] = "Opens anywhere", ["png"] = "Lossless", ["webp"] = "Smallest",
    };

    private static readonly (string Label, string Detail, int Quality)[] Qualities = [("Maximum", "Q 100", 100), ("High", "Q 90", 90), ("Balanced", "Q 80", 80), ("Compact", "Q 60", 60)];
    private static readonly (string Label, string Detail, int Max)[] Sizes = [("Original", "Full size", 0), ("1920 px", "Long edge", 1920), ("1080 px", "Long edge", 1080)];

    /// <summary>Extensions the interface's own converters know but the engines here don't.</summary>
    private static readonly Dictionary<string, string> MoreKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["heic"] = "image", ["heif"] = "image", ["avif"] = "image", ["svg"] = "image", ["ico"] = "image", ["tif"] = "image", ["tiff"] = "image",
        ["3gp"] = "video", ["wmv"] = "video", ["aac"] = "audio", ["opus"] = "audio", ["wma"] = "audio",
    };

    /// <summary>image, pdf, video, audio, doc, data, archive or other: the kinds the interface colours files by.</summary>
    public static string KindOf(string name) => FormatRegistry.FindByPath(name) is { } f ? KindOf(f) : MoreKinds.GetValueOrDefault(Path.GetExtension(name).TrimStart('.'), "other");

    private static string KindOf(FileFormat f) => f.Id == "pdf" ? "pdf" : f.Category switch
    {
        FormatCategory.Image => "image", FormatCategory.Document => "doc", FormatCategory.Data => "data",
        FormatCategory.Audio => "audio", FormatCategory.Video => "video", FormatCategory.Archive => "archive", _ => "other",
    };

    public static IEnumerable<string> ExtensionsOf(string kind) =>
        FormatRegistry.Known.Where(f => KindOf(f) == kind).SelectMany(f => f.Extensions).Concat(MoreKinds.Where(m => m.Value == kind).Select(m => m.Key));

    public Plan Plan(IReadOnlyList<string> names) => new(Formats(names), Actions(names));

    /* ---------- Formats ---------- */

    private List<Target> Formats(IReadOnlyList<string> names)
    {
        var formats = names.Select(FormatRegistry.FindByPath).ToList();
        var allKnown = formats.All(f => f != null);
        var known = formats.OfType<FileFormat>().Select(f => f.Id).Distinct().ToList();

        HashSet<string> targets = [];
        if (allKnown)
            targets = known.Select(id =>
            {
                var t = host.Planner.TargetsFrom(id).Where(x => FormatRegistry.FindById(x) is { Writable: true }).ToHashSet();
                if (known.Count == 1) t.Remove(id);
                return t;
            }).Aggregate((a, b) => [.. a.Intersect(b)]);
        // Text from a picture only means something with text recognition; without it the route gives an empty file.
        if (!host.Engines.IsInstalled("tesseract") && formats.Any(f => f?.Category == FormatCategory.Image)) targets.Remove("txt");
        targets.Remove("zip");

        var list = targets.OrderBy(Rank).ThenBy(t => t).Select(Format).ToList();
        if (known.Count == 1 && allKnown) list.AddRange(Missing(known[0], targets));

        if (names.Count > 1 && allKnown && known.All(k => k == "pdf" || host.Planner.Plan(k, "pdf") is not null))
            list.Add(new("f:merge-pdf", "format", "One PDF") { Hint = "Merged", Category = "pdf", Batch = true });
        if (known.Count == 1 && allKnown && formats[0]!.Category == FormatCategory.Archive)
            list.Insert(0, new("f:unpack", "format", "Unpack") { Hint = "All files", Category = "archive" });
        list.Add(new("f:zip-all", "format", names.Count > 1 ? "ZIP all" : "ZIP") { Hint = "Packed", Category = "archive", Ext = "zip", Batch = true });
        return list;
    }

    private static int Rank(string t) => Array.IndexOf(Preference, t) is var i && i < 0 ? 999 : i;

    private Target Format(string id)
    {
        var f = FormatRegistry.FindById(id)!;
        var t = new Target($"f:{id}", "format", id == "tgz" ? "TAR.GZ" : id.ToUpperInvariant()) { Hint = Hints.GetValueOrDefault(id), Category = KindOf(f), Ext = f.Extensions[0] };
        if (id is "jpg" or "webp") return t with { Options = Qualities.Select(q => new Option(q.Label, q.Detail)).ToList(), DefaultOption = Quality >= 95 ? 0 : Quality >= 85 ? 1 : Quality >= 70 ? 2 : 3 };
        if (id == "png") return t with { Options = Sizes.Select(s => new Option(s.Label, s.Detail)).ToList(), DefaultOption = 0 };
        return t;
    }

    /// <summary>Formats an engine would add if it were on this PC.</summary>
    private IEnumerable<Target> Missing(string from, HashSet<string> have) =>
        host.Converters.Where(c => !c.GetStatus().Available && host.Manifest.Find(c.Id) is { } e && e.Downloads.ContainsKey(Tools.Core.Engines.EnginePlatform.Current))
            .SelectMany(c => c.Edges.Where(e => e.From == from && !have.Contains(e.To) && FormatRegistry.FindById(e.To) is { Writable: true }).Select(e => (Converter: c, e.To)))
            .GroupBy(x => x.To).Select(g => g.First()).OrderBy(x => Rank(x.To)).Take(6)
            .Select(x => Format(x.To) with { Blocked = $"Needs {host.Manifest.Find(x.Converter.Id)!.Name}", Engine = x.Converter.Id });

    /* ---------- Actions ---------- */

    private sealed record Act(string Id, string Label, string Tool, IReadOnlyList<IReadOnlyDictionary<string, string>> Variants)
    {
        public IReadOnlyList<Option>? Options { get; init; }
        public int Default { get; init; }
        public string? Form { get; init; }
        public bool Media { get; init; }
        public bool Batch { get; init; }
    }

    private static IReadOnlyDictionary<string, string> V(params (string K, string V)[] values) => values.ToDictionary(v => v.K, v => v.V);
    private static readonly IReadOnlyList<IReadOnlyDictionary<string, string>> Plain = [V()];
    private static readonly IReadOnlyList<IReadOnlyDictionary<string, string>> Turns = [V(("degrees", "90")), V(("degrees", "180")), V(("degrees", "270"))];
    private static readonly IReadOnlyList<Option> TurnNames = [new("Right", "90°"), new("Upside down", "180°"), new("Left", "90°")];

    private static List<Act> ActsFor(string kind, bool many) => kind switch
    {
        "image" =>
        [
            new("Compress", "Compress", "image-compress", [V(("quality", "85")), V(("quality", "70")), V(("quality", "50"))]) { Options = [new("Light", "Q 85"), new("Balanced", "Q 70"), new("Small", "Q 50")], Default = 1 },
            new("Resize", "Resize", "image-resize", [V(("percent", "50")), V(("width", "1920"), ("height", "1920")), V(("width", "1080"), ("height", "1080")), V(("width", "1080"), ("height", "1080"), ("mode", "fill"))]) { Options = [new("Half", "50%"), new("1920 px", "Long edge"), new("1080 px", "Long edge"), new("Square", "1:1 crop")], Default = 1 },
            new("Rotate", "Rotate", "image-rotate", Turns) { Options = TurnNames },
            new("Strip EXIF", "Strip metadata", "exif-remover", Plain),
            new("Crop", "Crop", "image-crop", Plain) { Form = "Crop" },
            new("Stamp", "Watermark", "image-watermark", Plain) { Form = "Add watermark" },
            new("Mono", "Black and white", "grayscale-image", Plain),
            new("Icon", "Windows icon", "image-to-ico", Plain),
        ],
        "pdf" =>
        [
            many ? new("Merge", "Merge PDFs", "pdf-merge", Plain) { Batch = true } : new("Split", "Split pages", "pdf-split", Plain) { Form = "Split" },
            new("Compress", "Compress", "pdf-compress", [V(("level", "light")), V(("level", "strong")), V(("level", "extreme"))]) { Options = [new("Light"), new("Strong"), new("Extreme")] },
            new("Rotate", "Rotate", "pdf-rotate", Turns) { Options = TurnNames },
            new("Numbers", "Page numbers", "pdf-page-numbers", Plain),
            new("Stamp", "Watermark", "pdf-watermark", Plain) { Form = "Add watermark" },
            new("Protect", "Add password", "pdf-protect", Plain) { Form = "Protect" },
            new("Unlock", "Remove password", "pdf-unlock", Plain) { Form = "Unlock" },
            new("Info", "File info", "pdf-inspector", Plain),
        ],
        "video" =>
        [
            new("Compress", "Compress", "video-compress", [V(("level", "light")), V(("level", "strong")), V(("level", "strong"), ("maxHeight", "720"))]) { Options = [new("Light"), new("Strong"), new("720p", "Strong")], Media = true },
            new("Trim", "Trim", "video-trim", Plain) { Form = "Trim", Media = true },
            new("GIF", "Make a GIF", "video-to-gif", Plain) { Media = true },
            new("Mute", "Mute", "mute-video", Plain) { Media = true },
            new("Audio", "Extract audio", "extract-audio", Plain) { Media = true },
            new("Rotate", "Rotate", "video-rotate", Turns) { Options = TurnNames, Media = true },
            new("Frames", "Contact sheet", "video-thumbnails", Plain) { Media = true },
            new("Info", "File info", "video-inspector", Plain) { Media = true },
        ],
        "audio" =>
        [
            new("Trim", "Trim", "audio-trimmer", Plain) { Form = "Trim", Media = true },
            new("Normalize", "Normalize", "normalize-audio", Plain) { Media = true },
            new("Louder", "Louder", "audio-volume", [V(("percent", "125")), V(("percent", "150")), V(("percent", "200"))]) { Options = [new("+25%"), new("+50%"), new("Double")], Media = true },
            new("Fade", "Fade", "audio-fade", Plain) { Media = true },
            new("Speed", "Speed", "audio-speed", [V(("factor", "0.75")), V(("factor", "1.25")), V(("factor", "1.5"))]) { Options = [new("0.75×"), new("1.25×"), new("1.5×")], Default = 1, Media = true },
            new("Silence", "Cut silence", "remove-silence", Plain) { Media = true },
            new("Mono", "Mono", "stereo-to-mono", Plain) { Media = true },
            new("Waveform", "Waveform", "audio-waveform", Plain) { Media = true },
        ],
        _ => [new("Info", "File info", "file-inspector", Plain)],
    };

    /// <summary>The one kind all files share. "other" for a mix, and for formats the engines here can't open: the interface has its own converters for those.</summary>
    private static string KindOf(IReadOnlyList<string> names) =>
        names.All(n => FormatRegistry.FindByPath(n) != null) && names.Select(KindOf).Distinct().ToList() is [var one] ? one : "other";

    private List<Target> Actions(IReadOnlyList<string> names)
    {
        var kind = KindOf(names);
        var media = host.Engines.IsInstalled("ffmpeg");
        return ActsFor(kind, names.Count > 1).Where(a => host.Tools.Find(a.Tool) != null).Select(a => new Target($"a:{a.Id}", "action", a.Label)
        {
            Icon = a.Id, Options = a.Options, DefaultOption = a.Options is null ? null : a.Default, Batch = a.Batch ? true : null,
            Fields = a.Form is null ? null : FieldsOf(host.Tools.Get(a.Tool)), Submit = a.Form,
            Blocked = a.Media && !media ? "Needs FFmpeg" : null, Engine = a.Media && !media ? "ffmpeg" : null,
        }).ToList();
    }

    public static List<Field> FieldsOf(ITool tool)
    {
        var fields = tool.Params.Select(p => new Field(p.Name, p.Label, p.Type switch
        {
            ParamType.Number => "number", ParamType.Bool => "toggle", ParamType.Choice => "select", _ => "text",
        }, p.Choices, Initial: p.Default)).ToList();
        if (tool.Input == ToolInput.Text) fields.Insert(0, new("$text", "Text", "area"));
        return fields;
    }

    /// <summary>Finds what a target id stands for, for the files it is about to run on.</summary>
    public Work Resolve(string id, int option, IReadOnlyList<string> names, IReadOnlyDictionary<string, string> input)
    {
        if (id.StartsWith("a:", StringComparison.Ordinal))
        {
            var act = ActsFor(KindOf(names), names.Count > 1).Concat(ActsFor("other", false)).FirstOrDefault(a => a.Id == id[2..]) ?? throw new ToolException("This action doesn't fit the file.");
            var values = new Dictionary<string, string>(act.Variants[Math.Clamp(option, 0, act.Variants.Count - 1)]);
            foreach (var (k, v) in input) values[k] = v;
            return new ToolWork(host.Tools.Get(act.Tool), values);
        }
        var format = id.StartsWith("f:", StringComparison.Ordinal) ? id[2..] : id;
        return new ConvertWork(format switch
        {
            "merge-pdf" => new Preset { Name = "One PDF", TargetFormat = "pdf", MergeIntoOne = true },
            "zip-all" => new Preset { Name = "ZIP", TargetFormat = "zip", MergeIntoOne = true },
            "unpack" => new Preset { Name = "Unpack", TargetFormat = FormatRegistry.Folder },
            "jpg" or "webp" => new Preset { Name = format, TargetFormat = format, ImageQuality = Qualities[Math.Clamp(option, 0, 3)].Quality },
            "png" => new Preset { Name = format, TargetFormat = format, MaxWidth = Sizes[Math.Clamp(option, 0, 2)].Max, MaxHeight = Sizes[Math.Clamp(option, 0, 2)].Max },
            _ => new Preset { Name = format, TargetFormat = format },
        });
    }
}
