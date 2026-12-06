using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Core.Toolkit;

namespace Tools.Engines;

/// <summary>The one place engines are registered. Order breaks ties: earlier wins.</summary>
public static class EngineRegistry
{
    public static IReadOnlyList<IConverter> CreateAll(EngineStore? optionalEngines = null) => [
        new SkiaImageConverter(),
        new ImagePdfConverter(),
        new PdfiumConverter(),
        new PdfTextConverter(),
        new MarkdownConverter(),
        new DataConverter(),
        new ArchiveConverter(),
        new SpreadsheetConverter(),
        new FfmpegConverter(optionalEngines),
        new LibreOfficeConverter(optionalEngines),
        new PandocConverter(optionalEngines),
        new TesseractConverter(optionalEngines),
    ];

    public static IJobTools CreateJobTools() => new JobTools();

    /// <summary>Every named tool (the JellyKit-style list). Audio and video tools are always listed; until FFmpeg is installed they say so.</summary>
    public static ToolCatalog CreateTools(EngineStore? optionalEngines = null) => new(WithAliases(BuiltInTools.All()
            .Concat(Toolkit.DataTools.All())
            .Concat(Toolkit.ImageTools.All())
            .Concat(Toolkit.PdfPageTools.All())
            .Concat(Toolkit.QrTools.All())
            .Concat(Toolkit.WebTools.All())
            .Concat(Toolkit.FileTools.All())
            .Concat(Toolkit.DocumentTools.All())
            .Concat(Toolkit.MediaTools.All(() => optionalEngines?.ExecutablePath(FfmpegConverter.EngineId)))));

    /// <summary>Names from JellyKit that point at a tool this app already has under another id.</summary>
    private static readonly (string Alias, string Name, string Target)[] Aliases =
    [
        ("exif-viewer", "EXIF viewer", "image-metadata"),
        ("gif-maker-media", "GIF maker (video)", "video-to-gif"),
    ];

    private static IEnumerable<ITool> WithAliases(IEnumerable<ITool> tools)
    {
        var list = tools.ToList();
        var byId = list.ToDictionary(t => t.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var (alias, name, target) in Aliases)
            if (!byId.ContainsKey(alias) && byId.TryGetValue(target, out var t)) list.Add(new AliasTool(alias, name, t));
        return list;
    }
}
