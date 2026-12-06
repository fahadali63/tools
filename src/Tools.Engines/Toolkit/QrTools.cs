using System.Globalization;
using System.Text;
using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Core.Toolkit;
using ZXing;
using ZXing.Common;
using ZXing.QrCode.Internal;

namespace Tools.Engines.Toolkit;

/// <summary>QR codes and barcodes: make them as PNG or SVG, and read them from pictures. Uses ZXing.Net (Apache 2.0).</summary>
public static class QrTools
{
    public const string Category = "QR and barcodes";

    private static readonly Dictionary<string, BarcodeFormat> Formats = new()
    {
        ["code128"] = BarcodeFormat.CODE_128, ["code39"] = BarcodeFormat.CODE_39, ["ean13"] = BarcodeFormat.EAN_13,
        ["ean8"] = BarcodeFormat.EAN_8, ["upca"] = BarcodeFormat.UPC_A, ["itf"] = BarcodeFormat.ITF, ["codabar"] = BarcodeFormat.CODABAR,
        ["datamatrix"] = BarcodeFormat.DATA_MATRIX, ["pdf417"] = BarcodeFormat.PDF_417,
    };

    private static ToolParam[] QrLook =>
    [
        new("scale", "Square size (px)", ParamType.Number, "10", Min: 1, Max: 100),
        new("margin", "Border (squares)", ParamType.Number, "2", Min: 0, Max: 20),
        new("errorCorrection", "Error correction", ParamType.Choice, "M", ["L", "M", "Q", "H"]),
        new("foreground", "Colour", ParamType.Text, "#000000"),
        new("background", "Background", ParamType.Text, "#FFFFFF"),
        new("format", "Format", ParamType.Choice, "png", ["png", "svg"]),
    ];

    public static IEnumerable<ITool> All()
    {
        yield return new CodeMaker("qr-generator", "QR code generator", ToolInput.Text, (text, a) => ("qr-code", Qr(text, a)), QrLook);

        yield return new CodeMaker("wifi-qr", "Wi-Fi QR code", ToolInput.None, (_, a) => ("wifi-qr", Qr(Wifi(a.Text("ssid"), a.Text("password"), a.Choice("security"), a.Bool("hidden")), a)),
        [
            new("ssid", "Network name"), new("password", "Password"),
            new("security", "Security", ParamType.Choice, "WPA", ["WPA", "WEP", "none"]), new("hidden", "Hidden network", ParamType.Bool, "false"), .. QrLook,
        ]);

        yield return new CodeMaker("vcard-qr", "Contact card QR code", ToolInput.None, (_, a) => ("contact-qr", Qr(VCard(a), a)),
        [
            new("name", "Full name"), new("phone", "Phone"), new("email", "Email"), new("organization", "Company"),
            new("title", "Job title"), new("website", "Website"), new("address", "Address"), .. QrLook,
        ]);

        ToolParam[] barLook =
        [
            new("scale", "Bar width (px)", ParamType.Number, "3", Min: 1, Max: 20),
            new("height", "Height (px)", ParamType.Number, "120", Min: 10, Max: 2000),
            new("showText", "Show the text under it", ParamType.Bool, "true"),
            new("foreground", "Colour", ParamType.Text, "#000000"),
            new("background", "Background", ParamType.Text, "#FFFFFF"),
            new("format", "Format", ParamType.Choice, "png", ["png", "svg"]),
        ];
        yield return new CodeMaker("barcode-generator", "Barcode generator", ToolInput.Text, (text, a) => ($"barcode-{a.Choice("type")}", Barcode(text.Trim(), a.Choice("type"), a)),
            [new("type", "Type", ParamType.Choice, "code128", [.. Formats.Keys]), .. barLook]);
        yield return new CodeMaker("ean-barcode", "EAN-13 barcode", ToolInput.Text, (text, a) => ("ean13", Barcode(Gtin(text, 13), "ean13", a)), barLook);
        yield return new CodeMaker("upc-barcode", "UPC-A barcode", ToolInput.Text, (text, a) => ("upc-a", Barcode(Gtin(text, 12), "upca", a)), barLook);

        yield return new FileTool("qr-scanner", "Read QR codes and barcodes", Category, ToolInput.Files, (r, _, ct) => Task.Run(() =>
        {
            var lines = new List<string>();
            foreach (var file in r.InputFiles)
            {
                ct.ThrowIfCancellationRequested();
                var found = Read(file);
                var prefix = r.InputFiles.Count > 1 ? $"{Path.GetFileName(file)}: " : "";
                if (found.Count == 0) lines.Add($"{prefix}no code found");
                foreach (var (format, text) in found) lines.Add($"{prefix}[{format}] {text}");
            }
            return ToolResult.OfText(string.Join("\n", lines));
        }, ct));
    }

    // ---------- content ----------

    /// <summary>The text phones read as "join this Wi-Fi network".</summary>
    public static string Wifi(string ssid, string password, string security, bool hidden)
    {
        if (ssid.Length == 0) throw new ToolException("Type the network name.");
        var type = security == "none" ? "nopass" : security;
        if (type != "nopass" && password.Length == 0) throw new ToolException("Type the password, or choose no security.");
        static string Esc(string s) => new StringBuilder(s).Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace(":", "\\:").Replace("\"", "\\\"").ToString();
        return $"WIFI:T:{type};S:{Esc(ssid)};{(type == "nopass" ? "" : $"P:{Esc(password)};")}{(hidden ? "H:true;" : "")};";
    }

    public static string VCard(ToolArgs a)
    {
        var name = a.Text("name").Trim();
        if (name.Length == 0) throw new ToolException("Type a name.");
        static string Esc(string s) => s.Replace("\\", "\\\\").Replace(",", "\\,").Replace(";", "\\;").Replace("\n", "\\n");
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var sb = new StringBuilder("BEGIN:VCARD\nVERSION:3.0\n");
        sb.Append("N:").Append(Esc(parts.Length > 1 ? parts[^1] : name)).Append(';').Append(Esc(parts.Length > 1 ? string.Join(' ', parts[..^1]) : "")).Append(";;;\n");
        sb.Append("FN:").Append(Esc(name)).Append('\n');
        void Line(string key, string field) { var v = a.Text(field).Trim(); if (v.Length > 0) sb.Append(key).Append(':').Append(Esc(v)).Append('\n'); }
        Line("ORG", "organization"); Line("TITLE", "title"); Line("TEL;TYPE=CELL", "phone"); Line("EMAIL", "email"); Line("URL", "website");
        if (a.Text("address").Trim() is { Length: > 0 } addr) sb.Append("ADR:;;").Append(Esc(addr)).Append(";;;;\n");
        return sb.Append("END:VCARD").ToString();
    }

    /// <summary>EAN-13 (length 13) or UPC-A (length 12): digits only; the last (check) digit is added, or checked if given.</summary>
    public static string Gtin(string text, int length)
    {
        var digits = new string(text.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        if (digits.Length is var n && (n < length - 1 || n > length) || !digits.All(char.IsAsciiDigit))
            throw new ToolException($"Type {length - 1} digits (or {length} with the check digit).");
        var body = digits[..(length - 1)];
        var check = CheckDigit(body);
        if (digits.Length == length && digits[^1] - '0' != check) throw new ToolException($"The check digit should be {check}, not {digits[^1]}.");
        return body + check;
    }

    public static int CheckDigit(string body)
    {
        var sum = 0;
        for (var i = 0; i < body.Length; i++)
            sum += (body[body.Length - 1 - i] - '0') * (i % 2 == 0 ? 3 : 1);
        return (10 - sum % 10) % 10;
    }

    // ---------- drawing ----------

    public sealed record Code(BitMatrix Matrix, int ModuleW, int ModuleH, string? Caption, SKColor Foreground, SKColor Background);

    private static Code Qr(string text, ToolArgs a)
    {
        if (text.Length == 0) throw new ToolException("Type the text or link for the QR code.");
        var hints = new Dictionary<EncodeHintType, object>
        {
            [EncodeHintType.ERROR_CORRECTION] = a.Choice("errorCorrection") switch { "L" => ErrorCorrectionLevel.L, "Q" => ErrorCorrectionLevel.Q, "H" => ErrorCorrectionLevel.H, _ => ErrorCorrectionLevel.M },
            [EncodeHintType.MARGIN] = a.Int("margin"),
            [EncodeHintType.CHARACTER_SET] = "UTF-8",
        };
        try
        {
            var m = new MultiFormatWriter().encode(text, BarcodeFormat.QR_CODE, 0, 0, hints);
            return new Code(m, a.Int("scale"), a.Int("scale"), null, Img.ParseColor(a.Text("foreground")), Img.ParseColor(a.Text("background")));
        }
        catch (WriterException e) { throw new ToolException($"That is too much text for one QR code. {e.Message}"); }
    }

    private static Code Barcode(string text, string type, ToolArgs a)
    {
        if (text.Length == 0) throw new ToolException("Type what the barcode should say.");
        var format = Formats[type];
        var twoD = format is BarcodeFormat.DATA_MATRIX or BarcodeFormat.PDF_417;
        try
        {
            var m = new MultiFormatWriter().encode(text, format, 0, twoD ? 0 : 1, new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = twoD ? 1 : 10 });
            var scale = a.Int("scale");
            return new Code(m, scale, twoD ? scale * (format == BarcodeFormat.PDF_417 ? 3 : 1) : a.Int("height"),
                a.Bool("showText") && !twoD ? text : null, Img.ParseColor(a.Text("foreground")), Img.ParseColor(a.Text("background")));
        }
        catch (Exception e) when (e is ArgumentException or WriterException or System.FormatException)
        {
            throw new ToolException($"This can't be a {type.ToUpperInvariant()} barcode: {e.Message}");
        }
    }

    public static byte[] Png(Code c)
    {
        var m = c.Matrix;
        var captionSize = c.Caption is null ? 0 : Math.Max(12, c.ModuleW * 6);
        using var bitmap = Img.New(m.Width * c.ModuleW, m.Height * c.ModuleH + (captionSize > 0 ? captionSize + captionSize / 2 : 0), c.Background);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = c.Foreground, IsAntialias = false })
        {
            for (var y = 0; y < m.Height; y++)
                foreach (var (x, len) in Runs(m, y))
                    canvas.DrawRect(x * c.ModuleW, y * c.ModuleH, len * c.ModuleW, c.ModuleH, paint);
            if (c.Caption is not null)
            {
                using var font = new SKFont(SKTypeface.FromFamilyName("Consolas") ?? SKTypeface.Default, captionSize);
                using var text = new SKPaint { Color = c.Foreground, IsAntialias = true };
                canvas.DrawText(c.Caption, bitmap.Width / 2f, m.Height * c.ModuleH + captionSize * 1.15f, SKTextAlign.Center, font, text);
            }
        }
        return Img.Encode(bitmap, "png", 100);
    }

    public static string Svg(Code c)
    {
        var m = c.Matrix;
        var captionSize = c.Caption is null ? 0 : Math.Max(12, c.ModuleW * 6);
        int w = m.Width * c.ModuleW, h = m.Height * c.ModuleH + (captionSize > 0 ? captionSize + captionSize / 2 : 0);
        var path = new StringBuilder();
        for (var y = 0; y < m.Height; y++)
            foreach (var (x, len) in Runs(m, y))
                path.Append(CultureInfo.InvariantCulture, $"M{x * c.ModuleW} {y * c.ModuleH}h{len * c.ModuleW}v{c.ModuleH}h-{len * c.ModuleW}z");
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{w}\" height=\"{h}\" viewBox=\"0 0 {w} {h}\" shape-rendering=\"crispEdges\">\n");
        if (c.Background.Alpha > 0) sb.Append($"<rect width=\"100%\" height=\"100%\" fill=\"{Hex(c.Background)}\"/>\n");
        sb.Append($"<path fill=\"{Hex(c.Foreground)}\" d=\"{path}\"/>\n");
        if (c.Caption is not null)
            sb.Append(CultureInfo.InvariantCulture, $"<text x=\"{w / 2}\" y=\"{m.Height * c.ModuleH + captionSize * 1.15:0.#}\" font-family=\"monospace\" font-size=\"{captionSize}\" text-anchor=\"middle\" fill=\"{Hex(c.Foreground)}\">{System.Net.WebUtility.HtmlEncode(c.Caption)}</text>\n");
        return sb.Append("</svg>\n").ToString();
    }

    private static string Hex(SKColor c) => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";

    private static IEnumerable<(int X, int Length)> Runs(BitMatrix m, int y)
    {
        var x = 0;
        while (x < m.Width)
        {
            if (!m[x, y]) { x++; continue; }
            var start = x;
            while (x < m.Width && m[x, y]) x++;
            yield return (start, x - start);
        }
    }

    // ---------- reading ----------

    /// <summary>Every QR code and barcode found in a picture, as (format, text).</summary>
    public static List<(string Format, string Text)> Read(string picture)
    {
        using var bitmap = Img.Load(picture);
        var found = Decode(bitmap);
        if (found.Count == 0 && Math.Max(bitmap.Width, bitmap.Height) > 1600)
        {
            using var smaller = Img.Fit(bitmap, 1600, 1600); // very large photos read better a little smaller
            found = Decode(smaller);
        }
        return found;
    }

    private static List<(string, string)> Decode(SKBitmap bitmap)
    {
        using var flat = Img.New(bitmap.Width, bitmap.Height, SKColors.White);
        using (var canvas = new SKCanvas(flat)) canvas.DrawBitmap(bitmap, 0, 0);
        var source = new RGBLuminanceSource(flat.Bytes, flat.Width, flat.Height, RGBLuminanceSource.BitmapFormat.RGBA32);
        var reader = new BarcodeReaderGeneric { AutoRotate = true, Options = { TryHarder = true, TryInverted = true } };
        var results = reader.DecodeMultiple(source) ?? [];
        return results.Select(r => (r.BarcodeFormat.ToString().Replace("_", "-"), r.Text)).Distinct().ToList();
    }
}

/// <summary>Makes a QR code or barcode file from text and settings. Needs a folder to save into.</summary>
public sealed class CodeMaker(string id, string name, ToolInput input, Func<string, ToolArgs, (string FileName, QrTools.Code Code)> make, ToolParam[] parameters) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => QrTools.Category;
    public ToolInput Input => input;
    public IReadOnlyList<ToolParam> Params => parameters;

    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default)
    {
        var folder = request.OutputFolder ?? throw new ToolException("Choose a folder to save into.");
        var args = new ToolArgs(parameters, request.Values);
        return Task.Run(() =>
        {
            var (fileName, code) = make(request.Text ?? "", args);
            var format = args.Choice("format");
            Directory.CreateDirectory(folder);
            var path = OutputPathResolver.Named(Path.Combine(folder, "x"), fileName, format, folder);
            if (format == "svg") File.WriteAllText(path, QrTools.Svg(code), new UTF8Encoding(false));
            else File.WriteAllBytes(path, QrTools.Png(code));
            return ToolResult.OfFiles(path);
        }, cancellationToken);
    }
}
