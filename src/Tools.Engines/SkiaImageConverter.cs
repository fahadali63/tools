using SkiaSharp;
using Tools.Core.Conversion;

namespace Tools.Engines;

/// <summary>Raster image conversion with SkiaSharp. Runs on Windows, Android and Linux with no extra software.</summary>
public sealed class SkiaImageConverter : IConverter
{
    private static readonly string[] Readable = ["png", "jpg", "webp", "bmp", "gif"];
    private static readonly string[] Writable = ["png", "jpg", "webp"];

    public string Id => "skia-image";
    public string DisplayName => "SkiaSharp images";

    public IReadOnlyList<ConversionEdge> Edges { get; } =
        Readable.SelectMany(from => Writable.Where(to => to != from).Select(to => new ConversionEdge(from, to))).ToList();

    public EngineStatus GetStatus() => EngineStatus.Ready;

    public Task ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var bitmap = SKBitmap.Decode(step.InputPath)
                           ?? throw new InvalidDataException("This image can't be read.");

        // JPG has no transparency: draw on white so see-through pixels don't turn black.
        using var source = step.To == "jpg" ? Flatten(bitmap) : bitmap.Copy();
        var format = step.To switch { "jpg" => SKEncodedImageFormat.Jpeg, "webp" => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
        using var image = SKImage.FromBitmap(source);
        using var data = image.Encode(format, Math.Clamp(step.Settings.ImageQuality, 1, 100)) ?? throw new InvalidOperationException("The image couldn't be written.");
        using var output = File.Create(step.OutputPath);
        data.SaveTo(output);
    }, cancellationToken);

    private static SKBitmap Flatten(SKBitmap bitmap)
    {
        var flat = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(flat);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(bitmap, 0, 0);
        return flat;
    }
}
