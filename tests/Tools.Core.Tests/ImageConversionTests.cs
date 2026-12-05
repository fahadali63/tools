using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class ImageConversionTests
{
    [Fact]
    public async Task Png_converts_to_jpg_and_keeps_the_source()
    {
        var dir = Directory.CreateTempSubdirectory("tools-test").FullName;
        try
        {
            var source = Path.Combine(dir, "pic.png");
            using (var bmp = new SKBitmap(8, 8))
            {
                bmp.Erase(SKColors.Red);
                using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(source, data.ToArray());
            }

            var service = new ConversionService(new RoutePlanner(EngineRegistry.CreateAll()));
            var result = await service.ConvertAsync(source, "jpg");

            Assert.True(result.Succeeded, result.Error);
            Assert.Equal("pic.jpg", Path.GetFileName(result.Output));
            Assert.True(File.Exists(source));
            using var decoded = SKBitmap.Decode(result.Output!);
            Assert.Equal(8, decoded.Width);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Missing_route_is_reported_not_thrown()
    {
        var service = new ConversionService(new RoutePlanner(EngineRegistry.CreateAll()));
        var result = await service.ConvertAsync("nope.png", "jpg");
        Assert.False(result.Succeeded);
    }
}
