using Tools.Core.Conversion;
using Tools.Core.Engines;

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
}
