using Tools.Core.Conversion;

namespace Tools.Engines;

/// <summary>The one place engines are registered. Order breaks ties: earlier wins.</summary>
public static class EngineRegistry
{
    public static IReadOnlyList<IConverter> CreateAll() => [
        new SkiaImageConverter(),
        new ImagePdfConverter(),
        new PdfiumConverter(),
        new PdfTextConverter(),
        new MarkdownConverter(),
        new DataConverter(),
    ];
}
