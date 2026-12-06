using SkiaSharp;
using Tools.Core.Toolkit;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class ImageToolsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-img").FullName;
    private readonly ToolCatalog _catalog = EngineRegistry.CreateTools();
    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>Left half red, right half blue.</summary>
    private string Picture(string name = "pic.png", int w = 200, int h = 100)
    {
        using var b = new SKBitmap(w, h);
        using (var c = new SKCanvas(b))
        {
            c.Clear(SKColors.Red);
            using var blue = new SKPaint { Color = SKColors.Blue };
            c.DrawRect(w / 2, 0, w - w / 2, h, blue);
        }
        var path = Path.Combine(_dir, name);
        using var data = SKImage.FromBitmap(b).Encode(name.EndsWith(".jpg") ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, 95);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private async Task<ToolResult> Run(string id, IReadOnlyList<string> files, params (string Key, string Value)[] values) =>
        await _catalog.Get(id).RunAsync(new ToolRequest(null, files, values.ToDictionary(v => v.Key, v => v.Value)));

    private static SKBitmap Open(string path) => SKBitmap.Decode(path)!;

    [Fact]
    public async Task Resize_modes()
    {
        var pic = Picture();
        using (var b = Open((await Run("image-resize", [pic], ("width", "100"))).Files[0])) Assert.Equal((100, 50), (b.Width, b.Height));
        using (var b = Open((await Run("image-resize", [pic], ("width", "50"), ("height", "50"), ("mode", "fill"))).Files[0])) Assert.Equal((50, 50), (b.Width, b.Height));
        using (var b = Open((await Run("image-resize", [pic], ("width", "50"), ("height", "50"), ("mode", "pad"))).Files[0]))
        {
            Assert.Equal((50, 50), (b.Width, b.Height));
            Assert.Equal(SKColors.White, b.GetPixel(25, 2));
        }
        using (var b = Open((await Run("image-resize", [pic], ("percent", "25"))).Files[0])) Assert.Equal((50, 25), (b.Width, b.Height));
        await Assert.ThrowsAsync<ToolException>(() => Run("image-resize", [pic]));
    }

    [Fact]
    public async Task Crop_rotate_flip()
    {
        var pic = Picture();
        using (var b = Open((await Run("image-crop", [pic], ("aspect", "1:1"))).Files[0])) Assert.Equal((100, 100), (b.Width, b.Height));
        using (var b = Open((await Run("image-crop", [pic], ("x", "150"), ("width", "10"))).Files[0]))
        {
            Assert.Equal((10, 100), (b.Width, b.Height));
            Assert.Equal(SKColors.Blue, b.GetPixel(5, 50));
        }
        using (var b = Open((await Run("image-rotate", [pic], ("degrees", "90"))).Files[0]))
        {
            Assert.Equal((100, 200), (b.Width, b.Height));
            Assert.Equal(SKColors.Red, b.GetPixel(50, 10)); // the left (red) side is now on top
        }
        using (var b = Open((await Run("image-flip", [pic])).Files[0])) Assert.Equal(SKColors.Blue, b.GetPixel(10, 50));
        using (var b = Open((await Run("circle-crop", [pic])).Files[0]))
        {
            Assert.Equal(0, b.GetPixel(1, 1).Alpha);
            Assert.Equal(255, b.GetPixel(50, 50).Alpha);
        }
    }

    [Fact]
    public async Task Colour_edits()
    {
        var pic = Picture();
        using (var b = Open((await Run("grayscale-image", [pic])).Files[0]))
        {
            var c = b.GetPixel(10, 10);
            Assert.Equal(c.Red, c.Green);
            Assert.Equal(c.Green, c.Blue);
        }
        using (var b = Open((await Run("invert-image", [pic])).Files[0])) Assert.Equal(new SKColor(0, 255, 255), b.GetPixel(10, 10));
        using (var b = Open((await Run("hue-shift", [pic], ("degrees", "120"))).Files[0]))
        {
            var c = b.GetPixel(10, 10);
            Assert.True(c.Green > 200 && c.Red < 50, c.ToString());
        }
        var jpg = (await Run("image-convert", [pic], ("format", "jpg"))).Files[0];
        Assert.EndsWith("pic-converted.jpg", jpg);
        using (var b = Open(jpg)) Assert.Equal(200, b.Width);
    }

    [Fact]
    public async Task Every_single_picture_edit_runs_with_its_defaults()
    {
        var pic = Picture("smoke.png", 64, 48);
        var needText = new Dictionary<string, (string, string)[]>
        {
            ["add-text-to-image"] = [("text", "Hello")], ["image-watermark"] = [("text", "©"), ("position", "tile")],
            ["add-caption"] = [("text", "A caption that is long enough to wrap onto two lines")], ["meme-generator"] = [("top", "top"), ("bottom", "bottom")],
            ["image-resize"] = [("width", "32")], ["batch-resize"] = [("width", "32")],
        };
        var single = _catalog.All.Where(t => t.Category == "Images" && t.Input is ToolInput.Files or ToolInput.File)
            .Where(t => t.Id is not ("image-combine" or "screenshot-stitch-vertical" or "screenshot-stitch-horizontal" or "image-compare" or "contact-sheet" or "sprite-sheet-generator"));
        foreach (var tool in single)
        {
            var result = await Run(tool.Id, [pic], needText.GetValueOrDefault(tool.Id, []));
            Assert.True(result.Files.Count > 0 || result.Text?.Length > 0, tool.Id);
            foreach (var f in result.Files) Assert.True(new FileInfo(f).Length > 0, $"{tool.Id}: {f}");
        }
    }

    [Fact]
    public async Task Icons_and_favicons()
    {
        var pic = Picture();
        var ico = (await Run("image-to-ico", [pic], ("sizes", "16,32,256"))).Files[0];
        var bytes = File.ReadAllBytes(ico);
        Assert.Equal(new byte[] { 0, 0, 1, 0, 3, 0 }, bytes[..6]);
        Assert.Equal(0, bytes[6 + 32]); // 256 is written as 0
        using (var codec = SKCodec.Create(ico)) Assert.NotNull(codec);

        var set = await Run("favicon-generator", [pic]);
        Assert.Contains(set.Files, f => f.EndsWith("favicon.ico"));
        Assert.Contains(set.Files, f => f.EndsWith("site.webmanifest"));
        Assert.Contains("apple-touch-icon", set.Text);
        using (var b = Open(set.Files.Single(f => f.EndsWith("android-chrome-512x512.png")))) Assert.Equal((512, 512), (b.Width, b.Height));

        var app = await Run("app-icon-generator", [pic], ("platform", "android"));
        Assert.Equal(6, app.Files.Count);
    }

    [Fact]
    public async Task Info_palette_and_base64()
    {
        var pic = Picture();
        Assert.Contains("Size: 200 x 100 px", (await Run("image-dimensions", [pic])).Text);
        var palette = (await Run("image-palette", [pic], ("count", "2"))).Text!.Split('\n');
        Assert.Equal(2, palette.Length);
        Assert.Contains(palette, l => l.StartsWith("#FF0000"));
        Assert.Contains(palette, l => l.StartsWith("#0000FF"));
        Assert.StartsWith("data:image/png;base64,iVBOR", (await Run("image-to-base64", [pic])).Text);
        Assert.Equal(10, (await Run("image-to-ascii", [pic], ("width", "40"))).Text!.Split('\n').Length);
    }

    [Fact]
    public async Task Several_pictures()
    {
        var a = Picture("a.png");
        var b = Picture("b.png", 100, 50);
        using (var s = Open((await Run("image-combine", [a, b], ("gap", "10"))).Files[0])) Assert.Equal((200, 160), (s.Width, s.Height));
        using (var s = Open((await Run("screenshot-stitch-horizontal", [a, b])).Files[0])) Assert.Equal((300, 100), (s.Width, s.Height));
        Assert.Equal(6, (await Run("image-split", [a], ("rows", "2"), ("columns", "3"))).Files.Count);
        var sprites = await Run("sprite-sheet-generator", [a, b]);
        Assert.Contains(".sprite-b { width: 100px; height: 50px; background-position: -200px -0px; }", sprites.Text);
        Assert.Equal("The pictures look the same.", (await Run("image-compare", [a, Picture("a2.png")])).Text);
        var inverted = (await Run("invert-image", [a])).Files[0];
        Assert.StartsWith("100% of pixels differ", (await Run("image-compare", [a, inverted])).Text);
        Assert.Single((await Run("contact-sheet", [a, b])).Files);
    }

    [Fact]
    public async Task Social_and_placeholder()
    {
        var pic = Picture();
        using (var b = Open((await Run("youtube-thumbnail-image", [pic])).Files[0])) Assert.Equal((1280, 720), (b.Width, b.Height));
        using (var b = Open((await Run("social-image-resizer", [pic], ("size", "instagram-story"))).Files[0])) Assert.Equal((1080, 1920), (b.Width, b.Height));
        var made = await _catalog.Get("placeholder-image").RunAsync(new ToolRequest(null, null, new Dictionary<string, string> { ["width"] = "300", ["height"] = "200" }, _dir));
        Assert.EndsWith("placeholder-300x200.png", made.Files[0]);
        var fav = await _catalog.Get("text-favicon").RunAsync(new ToolRequest(null, null, new Dictionary<string, string> { ["text"] = "AB" }, _dir));
        Assert.Contains(fav.Files, f => f.EndsWith("favicon.ico"));
        await Assert.ThrowsAsync<ToolException>(() => _catalog.Get("placeholder-image").RunAsync(new ToolRequest()));
    }

    [Fact]
    public async Task Jpeg_with_exif_rotation_is_turned_upright()
    {
        // A 2x1 JPEG whose EXIF says "rotate 90 clockwise" (orientation 6) must load as 1x2.
        var pic = Picture("r.jpg", 40, 20);
        var jpeg = File.ReadAllBytes(pic);
        byte[] exif = [0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6, 0, 0, 0, 0, 0, 0];
        var rotated = Path.Combine(_dir, "rotated.jpg");
        File.WriteAllBytes(rotated, [.. jpeg[..2], .. exif, .. jpeg[2..]]);
        Assert.Contains("Size: 20 x 40 px", (await Run("image-dimensions", [rotated])).Text);
        using var b = Open((await Run("exif-remover", [rotated])).Files[0]);
        Assert.Equal((20, 40), (b.Width, b.Height));
    }
}
