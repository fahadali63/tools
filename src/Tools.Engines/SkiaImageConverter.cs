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

    public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<string>>(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var decoded = SKBitmap.Decode(step.InputPath)
                            ?? throw new InvalidDataException("This image can't be read.");
        using var bitmap = Shrink(decoded, step.Settings.MaxWidth, step.Settings.MaxHeight);

        // JPG has no transparency: draw on white so see-through pixels don't turn black.
        using var source = step.To == "jpg" ? Flatten(bitmap) : bitmap.Copy();
        var format = step.To switch { "jpg" => SKEncodedImageFormat.Jpeg, "webp" => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
        using var image = SKImage.FromBitmap(source);
        using var data = image.Encode(format, Math.Clamp(step.Settings.ImageQuality, 1, 100)) ?? throw new InvalidOperationException("The image couldn't be written.");
        using var output = File.Create(step.OutputPath);
        data.SaveTo(output);
        return [step.OutputPath];
    }, cancellationToken);

    /// <summary>A copy no larger than the limits (0 = no limit), keeping its proportions. Never enlarges.</summary>
    internal static SKBitmap Shrink(SKBitmap bitmap, int maxWidth, int maxHeight)
    {
        var scale = 1.0;
        if (maxWidth > 0 && bitmap.Width > maxWidth) scale = Math.Min(scale, maxWidth / (double)bitmap.Width);
        if (maxHeight > 0 && bitmap.Height > maxHeight) scale = Math.Min(scale, maxHeight / (double)bitmap.Height);
        if (scale >= 1) return bitmap.Copy();
        var info = new SKImageInfo(Math.Max(1, (int)Math.Round(bitmap.Width * scale)), Math.Max(1, (int)Math.Round(bitmap.Height * scale)));
        return bitmap.Resize(info, new SKSamplingOptions(SKCubicResampler.Mitchell))
               ?? throw new InvalidOperationException("The image couldn't be resized.");
    }

    private static SKBitmap Flatten(SKBitmap bitmap)
    {
        var flat = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(flat);
        canvas.Clear(SKColors.White);
        canvas.DrawBitmap(bitmap, 0, 0);
        return flat;
    }
}
