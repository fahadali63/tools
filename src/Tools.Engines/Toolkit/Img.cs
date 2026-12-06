using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using SkiaSharp;
using Tools.Core.Toolkit;

namespace Tools.Engines.Toolkit;

/// <summary>The picture helpers behind the image tools. Bitmaps are RGBA, premultiplied, with EXIF rotation applied.</summary>
public static class Img
{
    private static SKImageInfo Info(int w, int h) => new(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
    private static readonly SKSamplingOptions Smooth = new(SKCubicResampler.Mitchell);

    public static SKBitmap New(int w, int h, SKColor? fill = null)
    {
        if (w < 1 || h < 1 || (long)w * h > 400_000_000) throw new ToolException("That picture size is too large.");
        var b = new SKBitmap(Info(w, h));
        b.Erase(fill ?? SKColors.Transparent);
        return b;
    }

    public static SKBitmap Load(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new ToolException($"{Path.GetFileName(path)} is not a picture this app can read.");
        if ((long)codec.Info.Width * codec.Info.Height > 400_000_000) throw new ToolException("That picture is too large.");
        using var raw = SKBitmap.Decode(codec) ?? throw new ToolException($"{Path.GetFileName(path)} could not be read.");
        using var normal = New(raw.Width, raw.Height);
        using (var canvas = new SKCanvas(normal)) canvas.DrawBitmap(raw, 0, 0);
        return codec.EncodedOrigin switch
        {
            SKEncodedOrigin.TopRight => Flip(normal, "horizontal"),
            SKEncodedOrigin.BottomRight => Rotate(normal, 180, ""),
            SKEncodedOrigin.BottomLeft => Flip(normal, "vertical"),
            SKEncodedOrigin.LeftTop => Flip(RotateOwned(normal, 90), "horizontal", dispose: true),
            SKEncodedOrigin.RightTop => Rotate(normal, 90, ""),
            SKEncodedOrigin.RightBottom => Flip(RotateOwned(normal, 90), "vertical", dispose: true),
            SKEncodedOrigin.LeftBottom => Rotate(normal, 270, ""),
            _ => normal.Copy(),
        };
    }

    private static SKBitmap RotateOwned(SKBitmap b, double degrees) => Rotate(b, degrees, "");

    public static string Mime(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".svg" => "image/svg+xml",
        ".ico" => "image/x-icon",
        ".avif" => "image/avif",
        _ => "image/png",
    };

    public static byte[] Encode(SKBitmap b, string ext, int quality)
    {
        using var source = ext == "jpg" ? Flatten(b, SKColors.White) : b.Copy();
        using var image = SKImage.FromBitmap(source);
        var format = ext switch { "jpg" => SKEncodedImageFormat.Jpeg, "webp" => SKEncodedImageFormat.Webp, _ => SKEncodedImageFormat.Png };
        using var data = image.Encode(format, Math.Clamp(quality, 1, 100)) ?? throw new ToolException("The picture could not be saved.");
        return data.ToArray();
    }

    /// <summary>Saves next to <paramref name="source"/> (or in <paramref name="folder"/>) as "name-suffix.ext". "same" keeps PNG, JPG or WebP; other inputs become PNG.</summary>
    public static string Save(SKBitmap b, string source, string? folder, string suffix, string format, int quality)
    {
        var ext = format;
        if (ext == "same")
        {
            ext = Path.GetExtension(source).TrimStart('.').ToLowerInvariant();
            if (ext == "jpeg") ext = "jpg";
            if (ext is not ("png" or "jpg" or "webp")) ext = "png";
        }
        var path = SecurityTools.Output(source, folder, $"{Path.GetFileNameWithoutExtension(source)}-{suffix}.{ext}");
        File.WriteAllBytes(path, Encode(b, ext, quality == 0 ? 90 : quality));
        return path;
    }

    public static SKBitmap Flatten(SKBitmap b, SKColor background)
    {
        var flat = New(b.Width, b.Height, background);
        using var canvas = new SKCanvas(flat);
        canvas.DrawBitmap(b, 0, 0);
        return flat;
    }

    public static SKColor ParseColor(string s)
    {
        var t = s.Trim();
        if (t.Length == 0) return SKColors.Transparent;
        if (!t.StartsWith('#') && Uri.IsHexDigit(t[0]) && t.All(Uri.IsHexDigit)) t = "#" + t;
        if (SKColor.TryParse(t, out var c)) return c;
        var named = typeof(SKColors).GetField(t.Replace(" ", ""), System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.IgnoreCase);
        if (named?.GetValue(null) is SKColor n) return n;
        throw new ToolException($"\"{s}\" is not a colour. Use #RRGGBB.");
    }

    public static byte Clamp(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);
    public static byte Luma(SKColor c) => Clamp(0.299 * c.Red + 0.587 * c.Green + 0.114 * c.Blue);

    public static SKBitmap Map(SKBitmap b, Func<SKColor, SKColor> map)
    {
        var pixels = b.Pixels;
        for (var i = 0; i < pixels.Length; i++) pixels[i] = map(pixels[i]);
        var result = New(b.Width, b.Height);
        result.Pixels = pixels;
        return result;
    }

    public static SKColor Hsl(SKColor c, double hueShift, double satScale, double lightAdd)
    {
        c.ToHsl(out var h, out var s, out var l);
        h = (float)(((h + hueShift) % 360 + 360) % 360);
        s = (float)Math.Clamp(s * satScale, 0, 100);
        l = (float)Math.Clamp(l + lightAdd, 0, 100);
        return SKColor.FromHsl(h, s, l, c.Alpha);
    }

    // ---------- geometry ----------

    public static SKBitmap ResizeExact(SKBitmap b, int w, int h)
    {
        if (w == b.Width && h == b.Height) return b.Copy();
        if ((long)w * h > 400_000_000) throw new ToolException("That size is too large.");
        return b.Resize(Info(w, h), Smooth) ?? throw new ToolException("The picture could not be resized.");
    }

    public static SKBitmap Fit(SKBitmap b, int maxW, int maxH)
    {
        var scale = Math.Min(maxW / (double)b.Width, maxH / (double)b.Height);
        return ResizeExact(b, Math.Max(1, (int)Math.Round(b.Width * scale)), Math.Max(1, (int)Math.Round(b.Height * scale)));
    }

    public static SKBitmap Fill(SKBitmap b, int w, int h)
    {
        using var cropped = CropRect(b, CenterAspect(b, w / (double)h));
        return ResizeExact(cropped, w, h);
    }

    public static SKBitmap Pad(SKBitmap b, int w, int h, SKColor background)
    {
        using var fitted = Fit(b, w, h);
        var result = New(w, h, background);
        using var canvas = new SKCanvas(result);
        canvas.DrawBitmap(fitted, (w - fitted.Width) / 2, (h - fitted.Height) / 2);
        return result;
    }

    public static SKRectI CenterSquare(SKBitmap b) => CenterAspect(b, 1);

    public static SKRectI CenterAspect(SKBitmap b, double ratio)
    {
        int w = b.Width, h = (int)Math.Round(b.Width / ratio);
        if (h > b.Height) { h = b.Height; w = (int)Math.Round(b.Height * ratio); }
        w = Math.Clamp(w, 1, b.Width);
        h = Math.Clamp(h, 1, b.Height);
        return SKRectI.Create((b.Width - w) / 2, (b.Height - h) / 2, w, h);
    }

    public static SKBitmap CropRect(SKBitmap b, SKRectI r)
    {
        if (r.Width < 1 || r.Height < 1) throw new ToolException("The crop area is empty.");
        var result = New(r.Width, r.Height);
        using var canvas = new SKCanvas(result);
        canvas.DrawBitmap(b, -r.Left, -r.Top);
        return result;
    }

    public static SKPath Oval(int w, int h)
    {
        var p = new SKPath();
        p.AddOval(new SKRect(0, 0, w, h));
        return p;
    }

    /// <summary>Keeps only what is inside the path; the rest becomes transparent.</summary>
    public static SKBitmap Mask(SKBitmap b, Func<int, int, SKPath> shape)
    {
        var result = New(b.Width, b.Height);
        using var canvas = new SKCanvas(result);
        using var path = shape(b.Width, b.Height);
        canvas.ClipPath(path, SKClipOperation.Intersect, antialias: true);
        canvas.DrawBitmap(b, 0, 0);
        return result;
    }

    public static SKBitmap Rotate(SKBitmap b, double degrees, string background)
    {
        var d = ((degrees % 360) + 360) % 360;
        var rad = d * Math.PI / 180;
        double cos = Math.Abs(Math.Cos(rad)), sin = Math.Abs(Math.Sin(rad));
        if (cos < 1e-9) cos = 0;
        if (sin < 1e-9) sin = 0;
        var w = (int)Math.Round(b.Width * cos + b.Height * sin);
        var h = (int)Math.Round(b.Width * sin + b.Height * cos);
        var result = New(Math.Max(1, w), Math.Max(1, h), ParseColor(background));
        using var canvas = new SKCanvas(result);
        canvas.Translate(w / 2f, h / 2f);
        canvas.RotateDegrees((float)d);
        canvas.Translate(-b.Width / 2f, -b.Height / 2f);
        canvas.DrawBitmap(b, 0, 0);
        return result;
    }

    public static SKBitmap Flip(SKBitmap b, string direction, bool dispose = false)
    {
        var result = New(b.Width, b.Height);
        using (var canvas = new SKCanvas(result))
        {
            var sx = direction is "horizontal" or "both" ? -1 : 1;
            var sy = direction is "vertical" or "both" ? -1 : 1;
            canvas.Scale(sx, sy, b.Width / 2f, b.Height / 2f);
            canvas.DrawBitmap(b, 0, 0);
        }
        if (dispose) b.Dispose();
        return result;
    }

    public static SKBitmap Border(SKBitmap b, int size, SKColor color)
    {
        var result = New(b.Width + size * 2, b.Height + size * 2, color);
        using var canvas = new SKCanvas(result);
        canvas.DrawBitmap(b, size, size);
        return result;
    }

    // ---------- effects ----------

    public static SKBitmap Blur(SKBitmap b, float sigma)
    {
        var result = New(b.Width, b.Height);
        using var canvas = new SKCanvas(result);
        using var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp, null) };
        canvas.DrawBitmap(b, 0, 0, paint);
        return result;
    }

    public static double[] SharpenKernel(double s) => [0, -s, 0, -s, 1 + 4 * s, -s, 0, -s, 0];

    public static SKBitmap Convolve(SKBitmap b, double[] k)
    {
        var src = b.Pixels;
        var dst = new SKColor[src.Length];
        int w = b.Width, h = b.Height;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                double r = 0, g = 0, bl = 0;
                for (var ky = -1; ky <= 1; ky++)
                    for (var kx = -1; kx <= 1; kx++)
                    {
                        var c = src[Math.Clamp(y + ky, 0, h - 1) * w + Math.Clamp(x + kx, 0, w - 1)];
                        var f = k[(ky + 1) * 3 + kx + 1];
                        r += c.Red * f; g += c.Green * f; bl += c.Blue * f;
                    }
                dst[y * w + x] = new SKColor(Clamp(r), Clamp(g), Clamp(bl), src[y * w + x].Alpha);
            }
        var result = New(w, h);
        result.Pixels = dst;
        return result;
    }

    public static SKBitmap Edges(SKBitmap b)
    {
        var src = b.Pixels;
        int w = b.Width, h = b.Height;
        var gray = src.Select(c => (double)Luma(c)).ToArray();
        var dst = new SKColor[src.Length];
        double G(int x, int y) => gray[Math.Clamp(y, 0, h - 1) * w + Math.Clamp(x, 0, w - 1)];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var gx = -G(x - 1, y - 1) - 2 * G(x - 1, y) - G(x - 1, y + 1) + G(x + 1, y - 1) + 2 * G(x + 1, y) + G(x + 1, y + 1);
                var gy = -G(x - 1, y - 1) - 2 * G(x, y - 1) - G(x + 1, y - 1) + G(x - 1, y + 1) + 2 * G(x, y + 1) + G(x + 1, y + 1);
                var v = Clamp(Math.Sqrt(gx * gx + gy * gy));
                dst[y * w + x] = new SKColor(v, v, v, 255);
            }
        var result = New(w, h);
        result.Pixels = dst;
        return result;
    }

    public static SKBitmap Pixelate(SKBitmap b, int block)
    {
        var sw = Math.Max(1, b.Width / block);
        var sh = Math.Max(1, b.Height / block);
        using var small = b.Resize(Info(sw, sh), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)) ?? throw new ToolException("Could not pixelate.");
        return small.Resize(Info(b.Width, b.Height), new SKSamplingOptions(SKFilterMode.Nearest)) ?? throw new ToolException("Could not pixelate.");
    }

    public static SKBitmap Vignette(SKBitmap b, double strength)
    {
        var result = b.Copy();
        using var canvas = new SKCanvas(result);
        var center = new SKPoint(b.Width / 2f, b.Height / 2f);
        var radius = (float)Math.Sqrt(b.Width * b.Width + b.Height * b.Height) / 2f;
        using var shader = SKShader.CreateRadialGradient(center, radius,
            [SKColors.Transparent, SKColors.Transparent, new SKColor(0, 0, 0, Clamp(255 * strength))], [0f, 0.45f, 1f], SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(new SKRect(0, 0, b.Width, b.Height), paint);
        return result;
    }

    public static SKBitmap Grain(SKBitmap b, int amount) => Map(b, c =>
    {
        var n = Random.Shared.Next(-amount, amount + 1);
        return new SKColor(Clamp(c.Red + n), Clamp(c.Green + n), Clamp(c.Blue + n), c.Alpha);
    });

    public static SKBitmap Sketch(SKBitmap b)
    {
        using var gray = Map(b, c => { var y = Luma(c); return new SKColor(y, y, y, 255); });
        using var inverted = Map(gray, c => new SKColor((byte)(255 - c.Red), (byte)(255 - c.Red), (byte)(255 - c.Red), 255));
        using var blurred = Blur(inverted, Math.Max(2, Math.Min(b.Width, b.Height) / 80f));
        var g = gray.Pixels;
        var bl = blurred.Pixels;
        var dst = new SKColor[g.Length];
        for (var i = 0; i < g.Length; i++)
        {
            var v = bl[i].Red >= 255 ? (byte)255 : Clamp(g[i].Red * 255.0 / (255 - bl[i].Red));
            dst[i] = new SKColor(v, v, v, 255);
        }
        var result = New(b.Width, b.Height);
        result.Pixels = dst;
        return result;
    }

    public static SKBitmap Halftone(SKBitmap b, int dot)
    {
        var result = New(b.Width, b.Height, SKColors.White);
        using var canvas = new SKCanvas(result);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var small = b.Resize(Info(Math.Max(1, b.Width / dot), Math.Max(1, b.Height / dot)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))!;
        for (var y = 0; y < small.Height; y++)
            for (var x = 0; x < small.Width; x++)
            {
                var darkness = 1 - Luma(small.GetPixel(x, y)) / 255.0;
                var r = (float)(dot / 2.0 * Math.Sqrt(darkness) * 1.2);
                if (r > 0.2f) canvas.DrawCircle(x * dot + dot / 2f, y * dot + dot / 2f, r, paint);
            }
        return result;
    }

    public static SKBitmap Redact(SKBitmap b, int x, int y, int w, int h, string style)
    {
        var area = SKRectI.Intersect(SKRectI.Create(x, y, w, h), SKRectI.Create(0, 0, b.Width, b.Height));
        if (area.IsEmpty) throw new ToolException("That area is outside the picture.");
        var result = b.Copy();
        using var canvas = new SKCanvas(result);
        if (style == "black")
        {
            using var paint = new SKPaint { Color = SKColors.Black };
            canvas.DrawRect(area, paint);
            return result;
        }
        using var part = CropRect(b, area);
        using var hidden = style == "blur" ? Blur(part, Math.Max(6, Math.Min(area.Width, area.Height) / 4f)) : Pixelate(part, Math.Max(4, Math.Min(area.Width, area.Height) / 6));
        canvas.DrawBitmap(hidden, area.Left, area.Top);
        return result;
    }

    public static SKBitmap ColorBlind(SKBitmap b, string type)
    {
        double[] m = type switch
        {
            "protanopia" => [0.567, 0.433, 0, 0.558, 0.442, 0, 0, 0.242, 0.758],
            "tritanopia" => [0.95, 0.05, 0, 0, 0.433, 0.567, 0, 0.475, 0.525],
            "achromatopsia" => [0.299, 0.587, 0.114, 0.299, 0.587, 0.114, 0.299, 0.587, 0.114],
            _ => [0.625, 0.375, 0, 0.7, 0.3, 0, 0, 0.3, 0.7],
        };
        return Map(b, c => new SKColor(
            Clamp(c.Red * m[0] + c.Green * m[1] + c.Blue * m[2]),
            Clamp(c.Red * m[3] + c.Green * m[4] + c.Blue * m[5]),
            Clamp(c.Red * m[6] + c.Green * m[7] + c.Blue * m[8]), c.Alpha));
    }

    // ---------- text ----------

    private static SKTypeface Face(bool bold) =>
        SKTypeface.FromFamilyName(null, bold ? SKFontStyle.Bold : SKFontStyle.Normal) ?? SKTypeface.Default;

    public static SKBitmap Text(SKBitmap b, ToolArgs a)
    {
        var text = a.Text("text");
        if (text.Trim().Length == 0) throw new ToolException("Type the text to add.");
        var result = b.Copy();
        using var canvas = new SKCanvas(result);
        using var font = new SKFont(Face(true), (float)(b.Width * a.Number("size") / 100));
        var color = ParseColor(a.Text("color"));
        using var paint = new SKPaint { Color = color.WithAlpha(Clamp(color.Alpha * a.Number("opacity") / 100)), IsAntialias = true };
        using var shadow = new SKPaint { Color = new SKColor(0, 0, 0, Clamp(140 * a.Number("opacity") / 100)), IsAntialias = true, ImageFilter = SKImageFilter.CreateBlur(font.Size / 20, font.Size / 20) };
        var width = font.MeasureText(text);
        var metrics = font.Metrics;
        var height = metrics.Descent - metrics.Ascent;
        var margin = Math.Max(8, b.Width * 0.03f);
        var offset = Math.Max(1, font.Size / 18);

        void Draw(float x, float baseline)
        {
            if (a.Bool("shadow")) canvas.DrawText(text, x + offset, baseline + offset, font, shadow);
            canvas.DrawText(text, x, baseline, font, paint);
        }

        var position = a.Choice("position");
        if (position == "tile")
        {
            canvas.RotateDegrees(-30, b.Width / 2f, b.Height / 2f);
            var stepX = width + font.Size * 2;
            var stepY = height * 3;
            var span = Math.Max(b.Width, b.Height) * 1.5f;
            for (var y = -span; y < span * 1.5f; y += stepY)
                for (var x = -span; x < span * 1.5f; x += stepX)
                    Draw(x, y);
            return result;
        }
        var left = position.EndsWith("left") || position == "left" ? margin : position.EndsWith("right") ? b.Width - margin - width : (b.Width - width) / 2;
        var top = position.StartsWith("top") ? margin : position.StartsWith("bottom") ? b.Height - margin - height : (b.Height - height) / 2;
        Draw(left, top - metrics.Ascent);
        return result;
    }

    public static SKBitmap Caption(SKBitmap b, string text, SKColor background, SKColor color)
    {
        if (text.Trim().Length == 0) throw new ToolException("Type the caption.");
        using var font = new SKFont(Face(false), Math.Max(12, b.Width / 24f));
        var lines = Wrap(text, font, b.Width * 0.92f);
        var lineHeight = font.Spacing;
        var bar = (int)Math.Ceiling(lines.Count * lineHeight + font.Size);
        var result = New(b.Width, b.Height + bar, background);
        using var canvas = new SKCanvas(result);
        canvas.DrawBitmap(b, 0, 0);
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        for (var i = 0; i < lines.Count; i++)
            canvas.DrawText(lines[i], (b.Width - font.MeasureText(lines[i])) / 2, b.Height + font.Size / 2 - font.Metrics.Ascent + i * lineHeight, font, paint);
        return result;
    }

    public static SKBitmap Meme(SKBitmap b, string top, string bottom)
    {
        if (top.Trim().Length + bottom.Trim().Length == 0) throw new ToolException("Type the top or bottom text.");
        var result = b.Copy();
        using var canvas = new SKCanvas(result);
        var face = SKTypeface.FromFamilyName("Impact") ?? Face(true);
        using var font = new SKFont(face, b.Width / 10f);
        using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var stroke = new SKPaint { Color = SKColors.Black, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(2, b.Width / 150f), StrokeJoin = SKStrokeJoin.Round };
        void Block(string text, bool atTop)
        {
            var lines = Wrap(text.ToUpperInvariant(), font, b.Width * 0.94f);
            var lh = font.Spacing;
            var y0 = atTop ? b.Height * 0.03f - font.Metrics.Ascent : b.Height * 0.97f - font.Metrics.Descent - (lines.Count - 1) * lh;
            for (var i = 0; i < lines.Count; i++)
            {
                var x = (b.Width - font.MeasureText(lines[i])) / 2;
                canvas.DrawText(lines[i], x, y0 + i * lh, font, stroke);
                canvas.DrawText(lines[i], x, y0 + i * lh, font, fill);
            }
        }
        if (top.Trim().Length > 0) Block(top, true);
        if (bottom.Trim().Length > 0) Block(bottom, false);
        return result;
    }

    private static List<string> Wrap(string text, SKFont font, float maxWidth)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r", "").Split('\n'))
        {
            var line = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && font.MeasureText(candidate) > maxWidth) { lines.Add(line); line = word; }
                else line = candidate;
            }
            lines.Add(line);
        }
        return lines;
    }

    // ---------- info ----------

    public static string Describe(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new ToolException($"{Path.GetFileName(path)} is not a picture this app can read.");
        var info = codec.Info;
        var (w, h) = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom
            ? (info.Height, info.Width) : (info.Width, info.Height);
        var g = Gcd(w, h);
        var sb = new StringBuilder();
        sb.AppendLine(Path.GetFileName(path));
        sb.AppendLine($"Size: {w} x {h} px ({w * (long)h / 1e6:0.##} MP), ratio {w / g}:{h / g}");
        sb.AppendLine($"Format: {codec.EncodedFormat}, file {new FileInfo(path).Length / 1024.0:0.#} KB");
        sb.AppendLine($"Transparency: {(info.AlphaType == SKAlphaType.Opaque ? "no" : "yes")}");
        if (codec.EncodedOrigin != SKEncodedOrigin.TopLeft) sb.AppendLine($"Camera rotation: {codec.EncodedOrigin}");
        if (codec.FrameCount > 1) sb.AppendLine($"Frames: {codec.FrameCount}");
        return sb.ToString().TrimEnd();
    }

    private static int Gcd(int a, int b) => b == 0 ? Math.Max(1, a) : Gcd(b, a % b);

    public static List<(SKColor Color, double Share)> Palette(SKBitmap b, int count)
    {
        using var small = b.Width * b.Height > 40_000 ? Fit(b, 200, 200) : b.Copy();
        var bins = new Dictionary<int, (long R, long G, long B, int N)>();
        var total = 0;
        foreach (var c in small.Pixels)
        {
            if (c.Alpha < 128) continue;
            var key = (c.Red >> 4) << 8 | (c.Green >> 4) << 4 | c.Blue >> 4;
            var e = bins.GetValueOrDefault(key);
            bins[key] = (e.R + c.Red, e.G + c.Green, e.B + c.Blue, e.N + 1);
            total++;
        }
        if (total == 0) return [];
        var chosen = new List<(SKColor Color, int N)>();
        foreach (var bin in bins.Values.OrderByDescending(v => v.N))
        {
            var color = new SKColor((byte)(bin.R / bin.N), (byte)(bin.G / bin.N), (byte)(bin.B / bin.N));
            var near = chosen.FindIndex(x => Distance(x.Color, color) < 48);
            if (near >= 0) chosen[near] = (chosen[near].Color, chosen[near].N + bin.N);
            else chosen.Add((color, bin.N));
        }
        return chosen.OrderByDescending(x => x.N).Take(count).Select(x => (x.Color, x.N / (double)total)).ToList();
    }

    private static double Distance(SKColor a, SKColor b) =>
        Math.Sqrt(Math.Pow(a.Red - b.Red, 2) + Math.Pow(a.Green - b.Green, 2) + Math.Pow(a.Blue - b.Blue, 2));

    public static string Ascii(SKBitmap b, int width, bool invert)
    {
        const string ramp = "@%#*+=-:. ";
        var height = Math.Max(1, (int)Math.Round(b.Height * (width / (double)b.Width) * 0.5));
        using var small = ResizeExact(b, width, height);
        var sb = new StringBuilder();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var c = small.GetPixel(x, y);
                var v = c.Alpha < 64 ? 255 : Luma(c);
                var i = (int)(v / 256.0 * ramp.Length);
                sb.Append(invert ? ramp[ramp.Length - 1 - i] : ramp[i]);
            }
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd('\n');
    }

    // ---------- several pictures ----------

    private static List<SKBitmap> LoadAll(IReadOnlyList<string> files, CancellationToken ct = default) =>
        files.Select(f => { ct.ThrowIfCancellationRequested(); return Load(f); }).ToList();

    private static string SaveNew(SKBitmap b, string firstInput, string? folder, string name)
    {
        var path = SecurityTools.Output(firstInput, folder, name);
        File.WriteAllBytes(path, Encode(b, Path.GetExtension(path).TrimStart('.'), 92));
        return path;
    }

    public static ToolResult Stitch(ToolRequest r, string direction, int gap, string background)
    {
        if (r.InputFiles.Count < 2) throw new ToolException("Add at least two pictures.");
        var all = LoadAll(r.InputFiles);
        try
        {
            var vertical = direction == "vertical";
            var w = vertical ? all.Max(b => b.Width) : all.Sum(b => b.Width) + gap * (all.Count - 1);
            var h = vertical ? all.Sum(b => b.Height) + gap * (all.Count - 1) : all.Max(b => b.Height);
            using var result = New(w, h, ParseColor(background));
            using (var canvas = new SKCanvas(result))
            {
                var pos = 0;
                foreach (var b in all)
                {
                    if (vertical) { canvas.DrawBitmap(b, (w - b.Width) / 2, pos); pos += b.Height + gap; }
                    else { canvas.DrawBitmap(b, pos, (h - b.Height) / 2); pos += b.Width + gap; }
                }
            }
            return ToolResult.OfFiles(SaveNew(result, r.InputFiles[0], r.OutputFolder, $"{Path.GetFileNameWithoutExtension(r.InputFiles[0])}-combined.png"));
        }
        finally { all.ForEach(b => b.Dispose()); }
    }

    public static ToolResult Grid(ToolRequest r, int columns, int cell, string name, CancellationToken ct)
    {
        var rows = (int)Math.Ceiling(r.InputFiles.Count / (double)columns);
        var cols = Math.Min(columns, r.InputFiles.Count);
        const int pad = 10;
        using var sheet = New(cols * (cell + pad) + pad, rows * (cell + pad) + pad, SKColors.White);
        using (var canvas = new SKCanvas(sheet))
        {
            for (var i = 0; i < r.InputFiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                using var b = Load(r.InputFiles[i]);
                using var t = Fit(b, cell, cell);
                var x = pad + i % columns * (cell + pad) + (cell - t.Width) / 2;
                var y = pad + i / columns * (cell + pad) + (cell - t.Height) / 2;
                canvas.DrawBitmap(t, x, y);
            }
        }
        return ToolResult.OfFiles(SaveNew(sheet, r.InputFiles[0], r.OutputFolder, $"{name}.jpg"));
    }

    public static ToolResult Sprites(ToolRequest r, int columns, CancellationToken ct)
    {
        var all = LoadAll(r.InputFiles, ct);
        try
        {
            var cw = all.Max(b => b.Width);
            var ch = all.Max(b => b.Height);
            var cols = Math.Min(columns, all.Count);
            var rows = (int)Math.Ceiling(all.Count / (double)cols);
            using var sheet = New(cols * cw, rows * ch);
            var css = new StringBuilder(".sprite { background-image: url(sprites.png); background-repeat: no-repeat; display: inline-block; }\n");
            using (var canvas = new SKCanvas(sheet))
            {
                for (var i = 0; i < all.Count; i++)
                {
                    int x = i % cols * cw, y = i / cols * ch;
                    canvas.DrawBitmap(all[i], x, y);
                    css.Append($".sprite-{TextTools.Slug(Path.GetFileNameWithoutExtension(r.InputFiles[i]))} {{ width: {all[i].Width}px; height: {all[i].Height}px; background-position: -{x}px -{y}px; }}\n");
                }
            }
            var png = SaveNew(sheet, r.InputFiles[0], r.OutputFolder, "sprites.png");
            var cssPath = SecurityTools.Output(r.InputFiles[0], r.OutputFolder, "sprites.css");
            File.WriteAllText(cssPath, css.ToString().Replace("sprites.png", Path.GetFileName(png)));
            return new ToolResult(css.ToString(), [png, cssPath]);
        }
        finally { all.ForEach(b => b.Dispose()); }
    }

    public static ToolResult Split(string file, string? folder, int rows, int columns, CancellationToken ct)
    {
        using var b = Load(file);
        if (rows > b.Height || columns > b.Width) throw new ToolException("More tiles than pixels.");
        var outputs = new List<string>();
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < columns; c++)
            {
                ct.ThrowIfCancellationRequested();
                int x0 = c * b.Width / columns, x1 = (c + 1) * b.Width / columns, y0 = r * b.Height / rows, y1 = (r + 1) * b.Height / rows;
                using var tile = CropRect(b, new SKRectI(x0, y0, x1, y1));
                outputs.Add(SaveNew(tile, file, folder, $"{Path.GetFileNameWithoutExtension(file)}-r{r + 1}c{c + 1}.png"));
            }
        return new ToolResult(null, outputs);
    }

    public static ToolResult Compare(ToolRequest r)
    {
        if (r.InputFiles.Count != 2) throw new ToolException("Pick exactly two pictures.");
        using var a = Load(r.InputFiles[0]);
        using var loaded = Load(r.InputFiles[1]);
        var resized = a.Width != loaded.Width || a.Height != loaded.Height;
        using var b = resized ? ResizeExact(loaded, a.Width, a.Height) : loaded.Copy();
        var pa = a.Pixels;
        var pb = b.Pixels;
        var diff = new SKColor[pa.Length];
        var changed = 0;
        for (var i = 0; i < pa.Length; i++)
        {
            var d = Math.Max(Math.Max(Math.Abs(pa[i].Red - pb[i].Red), Math.Abs(pa[i].Green - pb[i].Green)), Math.Max(Math.Abs(pa[i].Blue - pb[i].Blue), Math.Abs(pa[i].Alpha - pb[i].Alpha)));
            if (d > 16) { changed++; diff[i] = new SKColor(255, 0, 0, 255); }
            else { var y = Luma(pa[i]); diff[i] = new SKColor(y, y, y, 60); }
        }
        using var map = New(a.Width, a.Height);
        map.Pixels = diff;
        var path = SaveNew(map, r.InputFiles[0], r.OutputFolder, $"{Path.GetFileNameWithoutExtension(r.InputFiles[0])}-diff.png");
        var text = changed == 0 ? "The pictures look the same." : $"{changed * 100.0 / pa.Length:0.##}% of pixels differ ({changed:N0} of {pa.Length:N0}).";
        if (resized) text += $"\nThe second picture was resized from {loaded.Width} x {loaded.Height} to compare.";
        return new ToolResult(text, [path]);
    }

    public static IReadOnlyList<string> GifFramesList(string file, string? folder, CancellationToken ct) => GifFrames(file, folder, ct).Files;

    public static ToolResult GifFrames(string file, string? folder, CancellationToken ct)
    {
        using var codec = SKCodec.Create(file) ?? throw new ToolException("This file can't be read.");
        var count = Math.Max(1, codec.FrameCount);
        if (count > 2000) throw new ToolException("This animation has too many frames.");
        var info = Info(codec.Info.Width, codec.Info.Height);
        var frames = new SKBitmap?[count];
        var outputs = new List<string>();
        var stem = Path.GetFileNameWithoutExtension(file);
        var digits = count.ToString(CultureInfo.InvariantCulture).Length;
        try
        {
            for (var i = 0; i < count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var frame = new SKBitmap(info);
                frame.Erase(SKColors.Transparent);
                var required = codec.FrameCount > 0 ? codec.FrameInfo[i].RequiredFrame : -1;
                if (required >= 0 && frames[required] is { } prior)
                    using (var canvas = new SKCanvas(frame)) canvas.DrawBitmap(prior, 0, 0);
                var result = codec.GetPixels(info, frame.GetPixels(), new SKCodecOptions(i, required));
                if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new ToolException($"Frame {i + 1} could not be read.");
                frames[i] = frame;
                outputs.Add(SaveNew(frame, file, folder, $"{stem}-frame{(i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')}.png"));
                // Frames are only needed while a later frame can build on them; keep memory flat on long GIFs.
                if (i >= 2 && frames[i - 2] is { } old && !Enumerable.Range(i + 1, Math.Min(4, count - i - 1)).Any(k => codec.FrameInfo[k].RequiredFrame == i - 2))
                { old.Dispose(); frames[i - 2] = null; }
            }
        }
        finally { foreach (var f in frames) f?.Dispose(); }
        return new ToolResult(null, outputs);
    }

    public static IReadOnlyList<string> Placeholder(ToolArgs a, string folder)
    {
        int w = a.Int("width"), h = a.Int("height");
        using var b = New(w, h, ParseColor(a.Text("background")));
        using var canvas = new SKCanvas(b);
        var text = a.Text("text").Trim().Length > 0 ? a.Text("text") : $"{w} × {h}";
        using var font = new SKFont(Face(true), Math.Max(8, Math.Min(w, h) / 8f));
        while (font.MeasureText(text) > w * 0.9f && font.Size > 6) font.Size *= 0.9f;
        using var paint = new SKPaint { Color = ParseColor(a.Text("color")), IsAntialias = true };
        canvas.DrawText(text, (w - font.MeasureText(text)) / 2, (h - (font.Metrics.Descent + font.Metrics.Ascent)) / 2, font, paint);
        var path = Tools.Core.Conversion.OutputPathResolver.Named(Path.Combine(folder, "x"), $"placeholder-{w}x{h}", "png", folder);
        File.WriteAllBytes(path, Encode(b, "png", 90));
        return [path];
    }
}

/// <summary>ICO files, favicon sets and app icon sizes.</summary>
public static class Icons
{
    public static byte[] SquarePng(SKBitmap b, int size)
    {
        using var fitted = Img.Fit(b, size, size);
        using var square = Img.New(size, size);
        using (var canvas = new SKCanvas(square)) canvas.DrawBitmap(fitted, (size - fitted.Width) / 2, (size - fitted.Height) / 2);
        return Img.Encode(square, "png", 100);
    }

    /// <summary>A Windows .ico holding one PNG per size (supported since Windows Vista).</summary>
    public static byte[] Ico(SKBitmap b, IReadOnlyList<int> sizes)
    {
        var images = sizes.Distinct().Order().Select(s => (Size: s, Data: SquarePng(b, s))).ToList();
        using var ms = new MemoryStream();
        var u16 = new byte[2];
        var u32 = new byte[4];
        void W16(int v) { BinaryPrimitives.WriteUInt16LittleEndian(u16, (ushort)v); ms.Write(u16); }
        void W32(int v) { BinaryPrimitives.WriteUInt32LittleEndian(u32, (uint)v); ms.Write(u32); }
        W16(0); W16(1); W16(images.Count);
        var offset = 6 + 16 * images.Count;
        foreach (var (size, data) in images)
        {
            ms.WriteByte((byte)(size >= 256 ? 0 : size));
            ms.WriteByte((byte)(size >= 256 ? 0 : size));
            ms.WriteByte(0); ms.WriteByte(0);
            W16(1); W16(32);
            W32(data.Length); W32(offset);
            offset += data.Length;
        }
        foreach (var (_, data) in images) ms.Write(data);
        return ms.ToArray();
    }

    private static string Folder(string input, string? folder, string name)
    {
        var parent = folder ?? Path.GetDirectoryName(Path.GetFullPath(input))!;
        var dir = Tools.Core.Conversion.OutputPathResolver.Named(input, name, "", parent);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static ToolResult FaviconSet(string input, string? folder)
    {
        using var b = Img.Load(input);
        var dir = Folder(input, folder, Path.GetFileNameWithoutExtension(input) + "-favicons");
        return new ToolResult(Write(b, dir), Directory.GetFiles(dir).Order().ToList());
    }

    private static string Write(SKBitmap b, string dir)
    {
        File.WriteAllBytes(Path.Combine(dir, "favicon.ico"), Ico(b, [16, 32, 48]));
        foreach (var (name, size) in new[] { ("favicon-16x16.png", 16), ("favicon-32x32.png", 32), ("apple-touch-icon.png", 180), ("android-chrome-192x192.png", 192), ("android-chrome-512x512.png", 512) })
            File.WriteAllBytes(Path.Combine(dir, name), SquarePng(b, size));
        File.WriteAllText(Path.Combine(dir, "site.webmanifest"), """
            {
              "icons": [
                { "src": "/android-chrome-192x192.png", "sizes": "192x192", "type": "image/png" },
                { "src": "/android-chrome-512x512.png", "sizes": "512x512", "type": "image/png" }
              ],
              "display": "standalone"
            }
            """);
        return """
            <link rel="icon" href="/favicon.ico" sizes="any">
            <link rel="icon" type="image/png" sizes="32x32" href="/favicon-32x32.png">
            <link rel="icon" type="image/png" sizes="16x16" href="/favicon-16x16.png">
            <link rel="apple-touch-icon" href="/apple-touch-icon.png">
            <link rel="manifest" href="/site.webmanifest">
            """;
    }

    private static readonly Dictionary<string, (string Name, int Size)[]> AppSizes = new()
    {
        ["android"] = [("mipmap-mdpi", 48), ("mipmap-hdpi", 72), ("mipmap-xhdpi", 96), ("mipmap-xxhdpi", 144), ("mipmap-xxxhdpi", 192), ("play-store", 512)],
        ["ios"] = [.. new[] { 20, 29, 40, 58, 60, 76, 80, 87, 120, 152, 167, 180, 1024 }.Select(s => ($"icon-{s}", s))],
        ["windows"] = [("Square44x44Logo", 44), ("Square71x71Logo", 71), ("Square150x150Logo", 150), ("Square310x310Logo", 310), ("StoreLogo", 50)],
        ["web"] = [("icon-192", 192), ("icon-512", 512), ("apple-touch-icon", 180)],
    };

    public static ToolResult AppIcons(string input, string? folder, string platform)
    {
        using var b = Img.Load(input);
        var dir = Folder(input, folder, Path.GetFileNameWithoutExtension(input) + "-icons");
        var outputs = new List<string>();
        foreach (var (key, sizes) in AppSizes.Where(kv => platform == "all" || kv.Key == platform))
        {
            var sub = Directory.CreateDirectory(Path.Combine(dir, key)).FullName;
            foreach (var (name, size) in sizes)
            {
                var path = Path.Combine(sub, $"{name}.png");
                File.WriteAllBytes(path, SquarePng(b, size));
                outputs.Add(path);
            }
            if (key == "windows")
            {
                var ico = Path.Combine(sub, "app.ico");
                File.WriteAllBytes(ico, Ico(b, [16, 24, 32, 48, 64, 128, 256]));
                outputs.Add(ico);
            }
        }
        return new ToolResult(null, outputs);
    }

    public static IReadOnlyList<string> TextFavicon(string text, SKColor background, SKColor color, bool round, string folder)
    {
        if (text.Trim().Length == 0) throw new ToolException("Type one to three letters.");
        using var b = Img.New(512, 512);
        using (var canvas = new SKCanvas(b))
        {
            using var bg = new SKPaint { Color = background, IsAntialias = true };
            if (round) canvas.DrawCircle(256, 256, 256, bg); else canvas.DrawRoundRect(0, 0, 512, 512, 96, 96, bg);
            using var font = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold) ?? SKTypeface.Default, 300);
            while (font.MeasureText(text) > 400 && font.Size > 20) font.Size *= 0.9f;
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            canvas.DrawText(text, (512 - font.MeasureText(text)) / 2, 256 - (font.Metrics.Ascent + font.Metrics.Descent) / 2, font, paint);
        }
        var dir = Tools.Core.Conversion.OutputPathResolver.Named(Path.Combine(folder, "x"), "text-favicon", "", folder);
        Directory.CreateDirectory(dir);
        Write(b, dir);
        return Directory.GetFiles(dir).Order().ToList();
    }
}
