using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using SkiaSharp;
using Tools.Core.Toolkit;

namespace Tools.Engines.Toolkit;

/// <summary>Picture edits with SkiaSharp: size, crop, turn, colour, effects, text, icons, stitching and more.</summary>
public static class ImageTools
{
    public const string Category = "Images";

    private static ToolParam Format() => new("format", "Save as", ParamType.Choice, "same", ["same", "png", "jpg", "webp"]);
    private static ToolParam Quality() => new("quality", "Quality", ParamType.Number, "90", Min: 1, Max: 100);
    private static ToolParam Amount(string def, double min, double max, string label = "Amount") => new("amount", label, ParamType.Number, def, Min: min, Max: max);

    /// <summary>One edit applied to every picture given; each result is saved next to it as "name-suffix.ext".</summary>
    private static FileTool Edit(string id, string name, string suffix, Func<SKBitmap, ToolArgs, SKBitmap> edit, params ToolParam[] extra) =>
        new(id, name, Category, ToolInput.Files, (r, a, ct) => Task.Run(() =>
        {
            var outputs = new List<string>();
            foreach (var file in r.InputFiles)
            {
                ct.ThrowIfCancellationRequested();
                using var source = Img.Load(file);
                using var result = edit(source, a);
                outputs.Add(Img.Save(result, file, r.OutputFolder, suffix, a.Choice("format"), a.Int("quality")));
            }
            return new ToolResult(null, outputs);
        }, ct), [.. extra, Format(), Quality()]);

    private static FileTool Pixels(string id, string name, string suffix, Func<SKColor, ToolArgs, SKColor> map, params ToolParam[] extra) =>
        Edit(id, name, suffix, (b, a) => Img.Map(b, c => map(c, a)), extra);

    public static IEnumerable<ITool> All()
    {
        // Size and shape
        var resizeParams = new[]
        {
            new ToolParam("width", "Width (px, 0 = auto)", ParamType.Number, "0", Min: 0, Max: 30000),
            new ToolParam("height", "Height (px, 0 = auto)", ParamType.Number, "0", Min: 0, Max: 30000),
            new ToolParam("percent", "Or scale (%)", ParamType.Number, "0", Min: 0, Max: 1000),
            new ToolParam("mode", "Fit", ParamType.Choice, "fit", ["fit", "fill", "stretch", "pad"]),
            new ToolParam("background", "Pad colour", ParamType.Text, "#FFFFFF"),
        };
        yield return Edit("image-resize", "Resize image", "resized", Resize, resizeParams);
        yield return Edit("batch-resize", "Batch resize", "resized", Resize, resizeParams);
        var cropParams = new[]
        {
            new ToolParam("x", "Left (px)", ParamType.Number, "0", Min: 0), new ToolParam("y", "Top (px)", ParamType.Number, "0", Min: 0),
            new ToolParam("width", "Width (px, 0 = rest)", ParamType.Number, "0", Min: 0), new ToolParam("height", "Height (px, 0 = rest)", ParamType.Number, "0", Min: 0),
            new ToolParam("aspect", "Or centre crop to ratio (e.g. 16:9)"),
        };
        yield return Edit("image-crop", "Crop image", "cropped", Crop, cropParams);
        yield return Edit("batch-crop", "Batch crop", "cropped", Crop, cropParams);
        yield return Edit("circle-crop", "Circle crop", "circle", (b, _) => Img.Mask(Img.CropRect(b, Img.CenterSquare(b)), Img.Oval));
        yield return Edit("rounded-corners", "Rounded corners", "rounded", (b, a) =>
        {
            var r = (float)(a.Number("radius") / 100 * Math.Min(b.Width, b.Height) / 2);
            return Img.Mask(b, (w, h) => { var p = new SKPath(); p.AddRoundRect(new SKRect(0, 0, w, h), r, r); return p; });
        }, new ToolParam("radius", "Radius (% of half the short side)", ParamType.Number, "20", Min: 0, Max: 100));
        var rotateParams = new[] { new ToolParam("degrees", "Degrees (clockwise)", ParamType.Number, "90", Min: -360, Max: 360), new ToolParam("background", "Fill colour (blank = clear)") };
        yield return Edit("image-rotate", "Rotate image", "rotated", (b, a) => Img.Rotate(b, a.Number("degrees"), a.Text("background")), rotateParams);
        yield return Edit("batch-rotate", "Batch rotate", "rotated", (b, a) => Img.Rotate(b, a.Number("degrees"), a.Text("background")), rotateParams);
        yield return Edit("image-flip", "Flip image", "flipped", (b, a) => Img.Flip(b, a.Choice("direction")),
            new ToolParam("direction", "Direction", ParamType.Choice, "horizontal", ["horizontal", "vertical", "both"]));
        yield return Edit("image-border", "Add border", "border", (b, a) => Img.Border(b, a.Int("size"), Img.ParseColor(a.Text("color"))),
            new ToolParam("size", "Width (px)", ParamType.Number, "20", Min: 1, Max: 2000), new ToolParam("color", "Colour", ParamType.Text, "#FFFFFF"));
        yield return new FileTool("social-image-resizer", "Social image sizes", Category, ToolInput.Files, (r, a, ct) => Social(r, a.Choice("size"), ct),
            new ToolParam("size", "Size", ParamType.Choice, "instagram-post", [.. SocialSizes.Keys]));
        foreach (var (key, (w, h, label)) in SocialSizes)
            yield return new FileTool($"{key}-image", label, Category, ToolInput.Files, (r, _, ct) => Social(r, key, ct));
        yield return new FileTool("profile-picture-maker", "Profile picture", Category, ToolInput.Files, (r, a, ct) => Task.Run(() =>
            new ToolResult(null, r.InputFiles.Select(f =>
            {
                using var b = Img.Load(f);
                using var square = Img.CropRect(b, Img.CenterSquare(b));
                using var sized = Img.ResizeExact(square, a.Int("size"), a.Int("size"));
                using var round = a.Bool("round") ? Img.Mask(sized, Img.Oval) : sized.Copy();
                return Img.Save(round, f, r.OutputFolder, "profile", "png", 90);
            }).ToList()), ct),
            new ToolParam("size", "Size (px)", ParamType.Number, "400", Min: 32, Max: 4096), new ToolParam("round", "Round", ParamType.Bool, "true"));

        // Colour
        yield return Pixels("grayscale-image", "Grayscale", "gray", (c, _) => { var y = Img.Luma(c); return new SKColor(y, y, y, c.Alpha); });
        yield return Pixels("invert-image", "Invert colours", "inverted", (c, _) => new SKColor((byte)(255 - c.Red), (byte)(255 - c.Green), (byte)(255 - c.Blue), c.Alpha));
        yield return Pixels("sepia-filter", "Sepia", "sepia", (c, _) => new SKColor(
            Img.Clamp(c.Red * .393 + c.Green * .769 + c.Blue * .189), Img.Clamp(c.Red * .349 + c.Green * .686 + c.Blue * .168),
            Img.Clamp(c.Red * .272 + c.Green * .534 + c.Blue * .131), c.Alpha));
        yield return Pixels("posterize-image", "Posterize", "poster", (c, a) =>
        {
            var levels = a.Int("levels");
            byte P(byte v) => Img.Clamp(Math.Round(v / 255.0 * (levels - 1)) * 255.0 / (levels - 1));
            return new SKColor(P(c.Red), P(c.Green), P(c.Blue), c.Alpha);
        }, new ToolParam("levels", "Levels", ParamType.Number, "4", Min: 2, Max: 64));
        yield return Pixels("threshold-image", "Black and white", "bw", (c, a) => Img.Luma(c) >= a.Int("level") ? new SKColor(255, 255, 255, c.Alpha) : new SKColor(0, 0, 0, c.Alpha),
            new ToolParam("level", "Threshold", ParamType.Number, "128", Min: 0, Max: 255));
        yield return Pixels("solarize-image", "Solarize", "solarized", (c, a) =>
        {
            var t = a.Int("level");
            byte S(byte v) => v >= t ? (byte)(255 - v) : v;
            return new SKColor(S(c.Red), S(c.Green), S(c.Blue), c.Alpha);
        }, new ToolParam("level", "Threshold", ParamType.Number, "128", Min: 0, Max: 255));
        yield return Pixels("gamma-correction", "Gamma", "gamma", (c, a) =>
        {
            var g = 1 / a.Number("gamma");
            byte G(byte v) => Img.Clamp(255 * Math.Pow(v / 255.0, g));
            return new SKColor(G(c.Red), G(c.Green), G(c.Blue), c.Alpha);
        }, new ToolParam("gamma", "Gamma", ParamType.Number, "1.5", Min: 0.1, Max: 5));
        yield return Pixels("hue-shift", "Hue shift", "hue", (c, a) => Img.Hsl(c, a.Number("degrees"), 1, 0), new ToolParam("degrees", "Degrees", ParamType.Number, "90", Min: -360, Max: 360));
        var adjust = new[]
        {
            new ToolParam("brightness", "Brightness (-100 to 100)", ParamType.Number, "0", Min: -100, Max: 100),
            new ToolParam("contrast", "Contrast (-100 to 100)", ParamType.Number, "0", Min: -100, Max: 100),
            new ToolParam("saturation", "Saturation (-100 to 100)", ParamType.Number, "0", Min: -100, Max: 100),
        };
        yield return Pixels("image-filters", "Brightness, contrast, saturation", "adjusted", Adjust, adjust);
        yield return Pixels("image-effects", "Image adjustments", "adjusted", Adjust, adjust);
        yield return Pixels("colorize-image", "Colorize", "tinted", (c, a) =>
        {
            var tint = Img.ParseColor(a.Text("color"));
            var y = Img.Luma(c) / 255.0;
            var s = a.Number("strength") / 100;
            return new SKColor(Img.Clamp(c.Red * (1 - s) + tint.Red * y * s), Img.Clamp(c.Green * (1 - s) + tint.Green * y * s), Img.Clamp(c.Blue * (1 - s) + tint.Blue * y * s), c.Alpha);
        }, new ToolParam("color", "Colour", ParamType.Text, "#3B82F6"), new ToolParam("strength", "Strength (%)", ParamType.Number, "80", Min: 0, Max: 100));
        yield return Pixels("duotone-generator", "Duotone", "duotone", (c, a) =>
        {
            var dark = Img.ParseColor(a.Text("dark"));
            var light = Img.ParseColor(a.Text("light"));
            var t = Img.Luma(c) / 255.0;
            return new SKColor(Img.Clamp(dark.Red + (light.Red - dark.Red) * t), Img.Clamp(dark.Green + (light.Green - dark.Green) * t), Img.Clamp(dark.Blue + (light.Blue - dark.Blue) * t), c.Alpha);
        }, new ToolParam("dark", "Shadow colour", ParamType.Text, "#1E1B4B"), new ToolParam("light", "Highlight colour", ParamType.Text, "#F472B6"));
        yield return Edit("color-blindness-simulator", "Colour blindness simulator", "simulated", (b, a) => Img.ColorBlind(b, a.Choice("type")),
            new ToolParam("type", "Type", ParamType.Choice, "deuteranopia", ["protanopia", "deuteranopia", "tritanopia", "achromatopsia"]));
        yield return Edit("image-color-blindness", "Colour blindness check", "simulated", (b, a) => Img.ColorBlind(b, a.Choice("type")),
            new ToolParam("type", "Type", ParamType.Choice, "deuteranopia", ["protanopia", "deuteranopia", "tritanopia", "achromatopsia"]));
        yield return Pixels("remove-white-background", "Remove white background", "clear", (c, a) =>
        {
            var tol = a.Int("tolerance");
            var dist = 255 - Math.Min(c.Red, Math.Min(c.Green, c.Blue));
            return dist <= tol ? new SKColor(c.Red, c.Green, c.Blue, 0) : c;
        }, new ToolParam("tolerance", "Tolerance", ParamType.Number, "20", Min: 0, Max: 255));
        yield return Pixels("green-screen-remover", "Green screen remover", "keyed", (c, a) =>
        {
            var key = Img.ParseColor(a.Text("color"));
            var d = Math.Sqrt(Math.Pow(c.Red - key.Red, 2) + Math.Pow(c.Green - key.Green, 2) + Math.Pow(c.Blue - key.Blue, 2));
            var tol = a.Number("tolerance") * 4.42;
            if (d <= tol) return new SKColor(c.Red, c.Green, c.Blue, 0);
            if (d <= tol * 1.3) return new SKColor(c.Red, c.Green, c.Blue, Img.Clamp(c.Alpha * (d - tol) / (tol * 0.3)));
            return c;
        }, new ToolParam("color", "Key colour", ParamType.Text, "#00FF00"), new ToolParam("tolerance", "Tolerance (%)", ParamType.Number, "35", Min: 1, Max: 100));

        // Effects
        yield return Edit("blur-image", "Blur", "blurred", (b, a) => Img.Blur(b, (float)a.Number("amount")), Amount("6", 0.5, 200, "Radius"));
        yield return Edit("sharpen-image", "Sharpen", "sharp", (b, a) => Img.Convolve(b, Img.SharpenKernel(a.Number("amount") / 100)), Amount("100", 1, 500, "Strength (%)"));
        yield return Edit("emboss-image", "Emboss", "emboss", (b, _) => Img.Convolve(b, [-2, -1, 0, -1, 1, 1, 0, 1, 2]));
        yield return Edit("edge-detection", "Edge detection", "edges", (b, _) => Img.Edges(b));
        yield return Edit("image-pixelate", "Pixelate", "pixelated", (b, a) => Img.Pixelate(b, a.Int("amount")), Amount("12", 2, 500, "Block size (px)"));
        yield return Edit("vignette-effect", "Vignette", "vignette", (b, a) => Img.Vignette(b, a.Number("amount") / 100), Amount("60", 0, 100, "Strength (%)"));
        yield return Edit("film-grain", "Film grain", "grain", (b, a) => Img.Grain(b, a.Int("amount")), Amount("25", 1, 128, "Strength"));
        yield return Edit("photo-to-sketch", "Photo to sketch", "sketch", (b, _) => Img.Sketch(b));
        yield return Edit("halftone-generator", "Halftone", "halftone", (b, a) => Img.Halftone(b, a.Int("amount")), Amount("8", 3, 100, "Dot size (px)"));
        yield return Edit("image-redact", "Redact area", "redacted", (b, a) => Img.Redact(b, a.Int("x"), a.Int("y"), a.Int("width"), a.Int("height"), a.Choice("style")),
            new ToolParam("x", "Left (px)", ParamType.Number, "0", Min: 0), new ToolParam("y", "Top (px)", ParamType.Number, "0", Min: 0),
            new ToolParam("width", "Width (px)", ParamType.Number, "100", Min: 1), new ToolParam("height", "Height (px)", ParamType.Number, "40", Min: 1),
            new ToolParam("style", "Style", ParamType.Choice, "black", ["black", "pixelate", "blur"]));

        // Text
        var textParams = new[]
        {
            new ToolParam("text", "Text"), new ToolParam("size", "Size (% of width)", ParamType.Number, "6", Min: 0.5, Max: 50),
            new ToolParam("color", "Colour", ParamType.Text, "#FFFFFF"), new ToolParam("opacity", "Opacity (%)", ParamType.Number, "100", Min: 0, Max: 100),
            new ToolParam("position", "Position", ParamType.Choice, "bottom-right", ["top-left", "top", "top-right", "left", "center", "right", "bottom-left", "bottom", "bottom-right", "tile"]),
            new ToolParam("shadow", "Shadow", ParamType.Bool, "true"),
        };
        yield return Edit("add-text-to-image", "Add text", "text", (b, a) => Img.Text(b, a), textParams);
        yield return Edit("image-watermark", "Watermark", "watermarked", (b, a) => Img.Text(b, a), textParams);
        yield return Edit("add-caption", "Add caption bar", "caption", (b, a) => Img.Caption(b, a.Text("text"), Img.ParseColor(a.Text("background")), Img.ParseColor(a.Text("color"))),
            new ToolParam("text", "Caption"), new ToolParam("background", "Bar colour", ParamType.Text, "#000000"), new ToolParam("color", "Text colour", ParamType.Text, "#FFFFFF"));
        yield return Edit("meme-generator", "Meme", "meme", (b, a) => Img.Meme(b, a.Text("top"), a.Text("bottom")),
            new ToolParam("top", "Top text"), new ToolParam("bottom", "Bottom text"));

        // Files and formats
        yield return Edit("image-compress", "Compress image", "small", (b, _) => b.Copy());
        yield return Edit("batch-compress", "Batch compress", "small", (b, _) => b.Copy());
        yield return Edit("image-optimizer", "Optimize image", "optimized", (b, _) => b.Copy());
        yield return Edit("exif-remover", "Remove EXIF data", "clean", (b, _) => b.Copy());
        yield return Edit("remove-metadata", "Remove metadata", "clean", (b, _) => b.Copy());
        yield return Edit("image-convert", "Convert image", "converted", (b, _) => b.Copy());
        yield return Edit("batch-convert", "Batch convert", "converted", (b, _) => b.Copy());
        foreach (var (from, to) in new[] { ("jpg", "png"), ("jpg", "webp"), ("png", "jpg"), ("png", "webp"), ("webp", "jpg"), ("webp", "png"), ("bmp", "png"), ("bmp", "jpg") })
            yield return new FileTool($"{from}-to-{to}", $"{from.ToUpperInvariant()} to {to.ToUpperInvariant()}", Category, ToolInput.Files, (r, a, ct) => Task.Run(() =>
            {
                var outputs = new List<string>();
                foreach (var file in r.InputFiles)
                {
                    ct.ThrowIfCancellationRequested();
                    using var source = Img.Load(file);
                    var path = SecurityTools.Output(file, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(file)}.{to}");
                    File.WriteAllBytes(path, Img.Encode(source, to, a.Int("quality")));
                    outputs.Add(path);
                }
                return new ToolResult(null, outputs);
            }, ct), Quality());
        yield return new FileTool("image-to-base64", "Image to Base64", Category, ToolInput.File, (r, a, _) =>
        {
            var bytes = File.ReadAllBytes(r.InputFiles[0]);
            var mime = Img.Mime(r.InputFiles[0]);
            var b64 = Convert.ToBase64String(bytes);
            return Task.FromResult(ToolResult.OfText(a.Choice("output") switch
            {
                "raw" => b64,
                "css" => $"background-image: url(\"data:{mime};base64,{b64}\");",
                "html" => $"<img src=\"data:{mime};base64,{b64}\" alt=\"\">",
                _ => $"data:{mime};base64,{b64}",
            }));
        }, new ToolParam("output", "Output", ParamType.Choice, "data-uri", ["data-uri", "raw", "css", "html"]));
        yield return new FileTool("image-to-ico", "Image to ICO", Category, ToolInput.Files, (r, a, ct) => Task.Run(() =>
        {
            var sizes = a.Text("sizes").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            if (sizes.Any(s => s is < 16 or > 256)) throw new ToolException("ICO sizes go from 16 to 256.");
            return new ToolResult(null, r.InputFiles.Select(f =>
            {
                using var b = Img.Load(f);
                var path = SecurityTools.Output(f, r.OutputFolder, Path.GetFileNameWithoutExtension(f) + ".ico");
                File.WriteAllBytes(path, Icons.Ico(b, sizes));
                return path;
            }).ToList());
        }, ct), new ToolParam("sizes", "Sizes", ParamType.Text, "16,24,32,48,64,128,256"));
        yield return new FileTool("favicon-generator", "Favicon set", Category, ToolInput.File, (r, _, ct) => Task.Run(() => Icons.FaviconSet(r.InputFiles[0], r.OutputFolder), ct));
        yield return new FileTool("app-icon-generator", "App icon sizes", Category, ToolInput.File, (r, a, ct) => Task.Run(() => Icons.AppIcons(r.InputFiles[0], r.OutputFolder, a.Choice("platform")), ct),
            new ToolParam("platform", "Platform", ParamType.Choice, "all", ["all", "android", "ios", "windows", "web"]));
        yield return new FileTool("gif-frames", "GIF to frames", Category, ToolInput.File, (r, _, ct) => Task.Run(() => Img.GifFrames(r.InputFiles[0], r.OutputFolder, ct), ct));
        yield return new FileTool("gif-to-png", "GIF to PNG frames", Category, ToolInput.File, (r, _, ct) => Task.Run(() => Img.GifFrames(r.InputFiles[0], r.OutputFolder, ct), ct));

        // Info
        yield return new FileTool("image-dimensions", "Image size", Category, ToolInput.Files, (r, _, _) => Task.FromResult(ToolResult.OfText(string.Join("\n", r.InputFiles.Select(Img.Describe)))));
        yield return new FileTool("image-metadata", "Image info", Category, ToolInput.Files, (r, _, _) => Task.FromResult(ToolResult.OfText(string.Join("\n\n", r.InputFiles.Select(Img.Describe)))));
        yield return new FileTool("image-palette", "Colour palette", Category, ToolInput.File, (r, a, _) =>
        {
            using var b = Img.Load(r.InputFiles[0]);
            return Task.FromResult(ToolResult.OfText(string.Join("\n", Img.Palette(b, a.Int("count")).Select(p => $"#{p.Color.Red:X2}{p.Color.Green:X2}{p.Color.Blue:X2}  {p.Share:P1}"))));
        }, new ToolParam("count", "Colours", ParamType.Number, "6", Min: 1, Max: 32));
        yield return new FileTool("color-extractor", "Colour extractor", Category, ToolInput.File, (r, a, _) =>
        {
            using var b = Img.Load(r.InputFiles[0]);
            return Task.FromResult(ToolResult.OfText(string.Join("\n", Img.Palette(b, a.Int("count")).Select(p => $"#{p.Color.Red:X2}{p.Color.Green:X2}{p.Color.Blue:X2}  rgb({p.Color.Red}, {p.Color.Green}, {p.Color.Blue})  {p.Share:P1}"))));
        }, new ToolParam("count", "Colours", ParamType.Number, "8", Min: 1, Max: 32));
        yield return new FileTool("image-to-ascii", "Image to ASCII", Category, ToolInput.File, (r, a, _) =>
        {
            using var b = Img.Load(r.InputFiles[0]);
            return Task.FromResult(ToolResult.OfText(Img.Ascii(b, a.Int("width"), a.Bool("invert"))));
        }, new ToolParam("width", "Characters wide", ParamType.Number, "100", Min: 10, Max: 400), new ToolParam("invert", "For dark backgrounds", ParamType.Bool, "false"));

        // Several pictures
        yield return new FileTool("image-combine", "Combine images", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Img.Stitch(r, a.Choice("direction"), a.Int("gap"), a.Text("background")), ct),
            new ToolParam("direction", "Direction", ParamType.Choice, "vertical", ["vertical", "horizontal"]),
            new ToolParam("gap", "Gap (px)", ParamType.Number, "0", Min: 0, Max: 1000), new ToolParam("background", "Background", ParamType.Text, "#FFFFFF"));
        yield return new FileTool("screenshot-stitch-vertical", "Stitch screenshots (vertical)", Category, ToolInput.Files, (r, _, ct) => Task.Run(() => Img.Stitch(r, "vertical", 0, "#FFFFFF"), ct));
        yield return new FileTool("screenshot-stitch-horizontal", "Stitch screenshots (horizontal)", Category, ToolInput.Files, (r, _, ct) => Task.Run(() => Img.Stitch(r, "horizontal", 0, "#FFFFFF"), ct));
        yield return new FileTool("contact-sheet", "Contact sheet", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Img.Grid(r, a.Int("columns"), a.Int("cell"), "contact-sheet", ct), ct),
            new ToolParam("columns", "Columns", ParamType.Number, "4", Min: 1, Max: 20), new ToolParam("cell", "Cell size (px)", ParamType.Number, "300", Min: 32, Max: 2000));
        yield return new FileTool("sprite-sheet-generator", "Sprite sheet", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Img.Sprites(r, a.Int("columns"), ct), ct),
            new ToolParam("columns", "Columns", ParamType.Number, "8", Min: 1, Max: 64));
        yield return new FileTool("image-split", "Split image into tiles", Category, ToolInput.File, (r, a, ct) => Task.Run(() => Img.Split(r.InputFiles[0], r.OutputFolder, a.Int("rows"), a.Int("columns"), ct), ct),
            new ToolParam("rows", "Rows", ParamType.Number, "1", Min: 1, Max: 50), new ToolParam("columns", "Columns", ParamType.Number, "3", Min: 1, Max: 50));
        yield return new FileTool("image-compare", "Compare images", Category, ToolInput.Files, (r, _, ct) => Task.Run(() => Img.Compare(r), ct));

        // Make from nothing
        yield return new GeneratorFileTool("placeholder-image", "Placeholder image", (a, folder) => Img.Placeholder(a, folder),
            new ToolParam("width", "Width", ParamType.Number, "1200", Min: 1, Max: 10000), new ToolParam("height", "Height", ParamType.Number, "630", Min: 1, Max: 10000),
            new ToolParam("background", "Background", ParamType.Text, "#CBD5E1"), new ToolParam("color", "Text colour", ParamType.Text, "#334155"),
            new ToolParam("text", "Text (blank = size)"));
        yield return new GeneratorFileTool("text-favicon", "Text favicon", (a, folder) => Icons.TextFavicon(a.Text("text"), Img.ParseColor(a.Text("background")), Img.ParseColor(a.Text("color")), a.Bool("round"), folder),
            new ToolParam("text", "Letters", ParamType.Text, "T"), new ToolParam("background", "Background", ParamType.Text, "#111827"),
            new ToolParam("color", "Text colour", ParamType.Text, "#FFFFFF"), new ToolParam("round", "Round", ParamType.Bool, "true"));
    }

    private static readonly Dictionary<string, (int W, int H, string Label)> SocialSizes = new()
    {
        ["instagram-post"] = (1080, 1080, "Instagram post"),
        ["instagram-story"] = (1080, 1920, "Instagram story"),
        ["linkedin-post"] = (1200, 627, "LinkedIn post"),
        ["linkedin-banner"] = (1584, 396, "LinkedIn banner"),
        ["x-post"] = (1600, 900, "X post"),
        ["x-header"] = (1500, 500, "X header"),
        ["youtube-thumbnail"] = (1280, 720, "YouTube thumbnail"),
        ["youtube-banner"] = (2560, 1440, "YouTube banner"),
    };

    private static Task<ToolResult> Social(ToolRequest r, string key, CancellationToken ct) => Task.Run(() =>
    {
        var (w, h, _) = SocialSizes[key];
        return new ToolResult(null, r.InputFiles.Select(f =>
        {
            using var b = Img.Load(f);
            using var result = Img.Fill(b, w, h);
            return Img.Save(result, f, r.OutputFolder, key, "jpg", 92);
        }).ToList());
    }, ct);

    private static SKBitmap Resize(SKBitmap b, ToolArgs a)
    {
        var percent = a.Number("percent");
        int w = a.Int("width"), h = a.Int("height");
        if (percent > 0) { w = Math.Max(1, (int)Math.Round(b.Width * percent / 100)); h = Math.Max(1, (int)Math.Round(b.Height * percent / 100)); return Img.ResizeExact(b, w, h); }
        if (w == 0 && h == 0) throw new ToolException("Give a width, a height or a percentage.");
        if (w == 0) w = Math.Max(1, (int)Math.Round(b.Width * (h / (double)b.Height)));
        if (h == 0) h = Math.Max(1, (int)Math.Round(b.Height * (w / (double)b.Width)));
        return a.Choice("mode") switch
        {
            "stretch" => Img.ResizeExact(b, w, h),
            "fill" => Img.Fill(b, w, h),
            "pad" => Img.Pad(b, w, h, Img.ParseColor(a.Text("background"))),
            _ => Img.Fit(b, w, h),
        };
    }

    private static SKBitmap Crop(SKBitmap b, ToolArgs a)
    {
        var aspect = a.Text("aspect").Trim();
        if (aspect.Length > 0)
        {
            var parts = aspect.Split(':', '/', 'x');
            if (parts.Length != 2 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var rw) || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var rh) || rw <= 0 || rh <= 0)
                throw new ToolException("Write the ratio like 16:9 or 1:1.");
            return Img.CropRect(b, Img.CenterAspect(b, rw / rh));
        }
        int x = a.Int("x"), y = a.Int("y"), w = a.Int("width"), h = a.Int("height");
        if (x >= b.Width || y >= b.Height) throw new ToolException($"The picture is only {b.Width} x {b.Height}.");
        if (w == 0) w = b.Width - x;
        if (h == 0) h = b.Height - y;
        return Img.CropRect(b, SKRectI.Create(x, y, Math.Min(w, b.Width - x), Math.Min(h, b.Height - y)));
    }

    private static SKColor Adjust(SKColor c, ToolArgs a)
    {
        var brightness = a.Number("brightness") / 100 * 255;
        var contrast = a.Number("contrast") / 100;
        var factor = contrast >= 0 ? 1 + contrast * 3 : 1 + contrast;
        var saturation = 1 + a.Number("saturation") / 100;
        double C(byte v) => (v - 128) * factor + 128 + brightness;
        double r = C(c.Red), g = C(c.Green), b = C(c.Blue);
        var y = 0.299 * r + 0.587 * g + 0.114 * b;
        return new SKColor(Img.Clamp(y + (r - y) * saturation), Img.Clamp(y + (g - y) * saturation), Img.Clamp(y + (b - y) * saturation), c.Alpha);
    }
}

/// <summary>A tool that makes a file from options alone (placeholder pictures, favicons). It needs an output folder.</summary>
public sealed class GeneratorFileTool(string id, string name, Func<ToolArgs, string, IReadOnlyList<string>> make, params ToolParam[] parameters) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => ImageTools.Category;
    public ToolInput Input => ToolInput.None;
    public IReadOnlyList<ToolParam> Params => parameters;

    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default)
    {
        var folder = request.OutputFolder ?? throw new ToolException("Choose a folder to save into.");
        Directory.CreateDirectory(folder);
        return Task.Run(() => new ToolResult(null, make(new ToolArgs(parameters, request.Values), folder)), cancellationToken);
    }
}
