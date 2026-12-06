using PDFtoImage;
using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Core.Pdf;

namespace Tools.Engines;

/// <summary>PDF to pictures with PDFium: one picture per chosen page (every page unless the preset picks some).</summary>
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

    public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<string>>(() =>
    {
        var pages = PageRange.Parse(step.Settings.Pages ?? "", PdfTools.PageCount(step.InputPath));
        var format = step.To switch { "jpg" => SKEncodedImageFormat.Jpeg, "webp" => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
        var outputs = new List<string>();
        using var pdf = File.OpenRead(step.InputPath);
        for (var n = 0; n < pages.Count; n++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            pdf.Position = 0;
            using var rendered = Conversion.ToImage(pdf, page: pages[n], leaveOpen: true, options: new RenderOptions(Dpi: 150));
            using var bitmap = SkiaImageConverter.Shrink(rendered, step.Settings.MaxWidth, step.Settings.MaxHeight);
            var path = pages.Count == 1
                ? step.OutputPath
                : Path.Combine(Path.GetDirectoryName(step.OutputPath)!,
                    $"{Path.GetFileNameWithoutExtension(step.OutputPath)}-{n + 1}{Path.GetExtension(step.OutputPath)}");
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(format, Math.Clamp(step.Settings.ImageQuality, 1, 100));
            using var output = File.Create(path);
            data.SaveTo(output);
            outputs.Add(path);
        }
        return outputs;
    }, cancellationToken);
}
