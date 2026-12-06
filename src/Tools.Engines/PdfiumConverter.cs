using PDFtoImage;
using SkiaSharp;
using Tools.Core.Conversion;

namespace Tools.Engines;

/// <summary>PDF to picture with PDFium. For now only the first page is written; page choice comes with presets.</summary>
public sealed class PdfiumConverter : IConverter
{
    public string Id => "pdfium";
    public string DisplayName => "PDFium";

    public IReadOnlyList<ConversionEdge> Edges { get; } =
    [
        new("pdf", "png", 10),
        new("pdf", "jpg", 10),
        new("pdf", "webp", 10),
    ];

    public EngineStatus GetStatus() => EngineStatus.Ready;

    public Task ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var pdf = File.OpenRead(step.InputPath);
        using var bitmap = Conversion.ToImage(pdf, page: 0, leaveOpen: true, options: new RenderOptions(Dpi: 150));
        var format = step.To switch { "jpg" => SKEncodedImageFormat.Jpeg, "webp" => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, Math.Clamp(step.Settings.ImageQuality, 1, 100));
        using var output = File.Create(step.OutputPath);
        data.SaveTo(output);
    }, cancellationToken);
}
