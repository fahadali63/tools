using SkiaSharp;
using Tools.Core.Conversion;

namespace Tools.Engines;

/// <summary>Picture to PDF with Skia's own PDF writer. One picture becomes one page sized to the picture.</summary>
public sealed class ImagePdfConverter : IConverter
{
    private static readonly string[] Sources = ["png", "jpg", "webp", "bmp", "gif"];

    public string Id => "skia-pdf";
    public string DisplayName => "Pictures to PDF";
    public IReadOnlyList<ConversionEdge> Edges { get; } = Sources.Select(s => new ConversionEdge(s, "pdf", 20)).ToList();
    public EngineStatus GetStatus() => EngineStatus.Ready;

    public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<string>>(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var bitmap = SKBitmap.Decode(step.InputPath) ?? throw new InvalidDataException("This image can't be read.");
        using var stream = File.Create(step.OutputPath);
        using var document = SKDocument.CreatePdf(stream);
        using var canvas = document.BeginPage(bitmap.Width, bitmap.Height);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(bitmap, 0, 0);
        document.EndPage();
        document.Close();
        return [step.OutputPath];
    }, cancellationToken);
}
