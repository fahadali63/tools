using System.Globalization;
using System.Text.RegularExpressions;

namespace Tools.Core.Toolkit;

/// <summary>A colour with 0-255 channels and 0-1 alpha.</summary>
public readonly record struct Rgba(double R, double G, double B, double A = 1)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = "#000000", ["white"] = "#ffffff", ["red"] = "#ff0000", ["lime"] = "#00ff00", ["green"] = "#008000", ["blue"] = "#0000ff",
        ["yellow"] = "#ffff00", ["cyan"] = "#00ffff", ["aqua"] = "#00ffff", ["magenta"] = "#ff00ff", ["fuchsia"] = "#ff00ff", ["gray"] = "#808080",
        ["grey"] = "#808080", ["silver"] = "#c0c0c0", ["maroon"] = "#800000", ["olive"] = "#808000", ["purple"] = "#800080", ["teal"] = "#008080",
        ["navy"] = "#000080", ["orange"] = "#ffa500", ["pink"] = "#ffc0cb", ["brown"] = "#a52a2a", ["gold"] = "#ffd700", ["indigo"] = "#4b0082",
        ["violet"] = "#ee82ee", ["coral"] = "#ff7f50", ["salmon"] = "#fa8072", ["tomato"] = "#ff6347", ["crimson"] = "#dc143c", ["khaki"] = "#f0e68c",
        ["beige"] = "#f5f5dc", ["ivory"] = "#fffff0", ["lavender"] = "#e6e6fa", ["turquoise"] = "#40e0d0", ["tan"] = "#d2b48c", ["chocolate"] = "#d2691e",
        ["transparent"] = "#00000000",
    };

    /// <summary>Reads #rgb, #rgba, #rrggbb, #rrggbbaa, rgb()/rgba(), hsl()/hsla() and common colour names.</summary>
    public static Rgba Parse(string text)
    {
        var t = text.Trim();
        if (Names.TryGetValue(t, out var named)) t = named;
        var hex = t.TrimStart('#');
        if (Regex.IsMatch(hex, "^([0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$"))
        {
            if (hex.Length <= 4) hex = string.Concat(hex.Select(c => $"{c}{c}"));
            int H(int i) => int.Parse(hex.Substring(i, 2), NumberStyles.HexNumber, Inv);
            return new Rgba(H(0), H(2), H(4), hex.Length == 8 ? H(6) / 255.0 : 1);
        }
        var m = Regex.Match(t, @"^(rgba?|hsla?)\(\s*([^)]*)\)$", RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var parts = m.Groups[2].Value.Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length is 3 or 4)
            {
                double P(int i, double scale)
                {
                    var s = parts[i].Trim().TrimEnd("deg".ToCharArray());
                    var pct = s.EndsWith('%');
                    if (!double.TryParse(s.TrimEnd('%'), NumberStyles.Float, Inv, out var v)) throw Bad(text);
                    return pct ? v / 100 * scale : v;
                }
                var a = parts.Length == 4 ? Math.Clamp(P(3, 1), 0, 1) : 1;
                if (m.Groups[1].Value.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
                    return new Rgba(Math.Clamp(P(0, 255), 0, 255), Math.Clamp(P(1, 255), 0, 255), Math.Clamp(P(2, 255), 0, 255), a);
                var c = FromHsl(P(0, 360), Math.Clamp(P(1, 1) > 1 ? P(1, 1) / 100 : P(1, 1), 0, 1), Math.Clamp(P(2, 1) > 1 ? P(2, 1) / 100 : P(2, 1), 0, 1));
                return c with { A = a };
            }
        }
        throw Bad(text);
    }

    private static ToolException Bad(string text) => new($"\"{text.Trim()}\" is not a colour. Use #3B82F6, rgb(59, 130, 246), hsl(217, 91%, 60%) or a name like teal.");

    public static Rgba FromHsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360 / 360;
        double Hue(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
        }
        if (s == 0) return new Rgba(l * 255, l * 255, l * 255);
        var q2 = l < 0.5 ? l * (1 + s) : l + s - l * s;
        var p2 = 2 * l - q2;
        return new Rgba(Hue(p2, q2, h + 1.0 / 3) * 255, Hue(p2, q2, h) * 255, Hue(p2, q2, h - 1.0 / 3) * 255);
    }

    /// <summary>Hue 0-360, saturation and lightness 0-1.</summary>
    public (double H, double S, double L) Hsl
    {
        get
        {
            double r = R / 255, g = G / 255, b = B / 255;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), l = (max + min) / 2;
            if (max == min) return (0, 0, l);
            var d = max - min;
            var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            var h = max == r ? (g - b) / d + (g < b ? 6 : 0) : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
            return (h * 60, s, l);
        }
    }

    public (double H, double S, double V) Hsv
    {
        get
        {
            double r = R / 255, g = G / 255, b = B / 255;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            return (Hsl.H, max == 0 ? 0 : d / max, max);
        }
    }

    public (double C, double M, double Y, double K) Cmyk
    {
        get
        {
            double r = R / 255, g = G / 255, b = B / 255, k = 1 - Math.Max(r, Math.Max(g, b));
            return k >= 1 ? (0, 0, 0, 1) : ((1 - r - k) / (1 - k), (1 - g - k) / (1 - k), (1 - b - k) / (1 - k), k);
        }
    }

    /// <summary>WCAG relative luminance.</summary>
    public double Luminance
    {
        get
        {
            static double C(double v) { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
            return 0.2126 * C(R) + 0.7152 * C(G) + 0.0722 * C(B);
        }
    }

    public static double Contrast(Rgba a, Rgba b)
    {
        double l1 = a.Luminance, l2 = b.Luminance;
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    /// <summary>The colour drawn over another, for colours that are partly see-through.</summary>
    public Rgba Over(Rgba background) =>
        A >= 1 ? this : new Rgba(R * A + background.R * (1 - A), G * A + background.G * (1 - A), B * A + background.B * (1 - A));

    public Rgba WithLightness(double l) { var (h, s, _) = Hsl; return FromHsl(h, s, Math.Clamp(l, 0, 1)) with { A = A }; }
    public Rgba Rotate(double degrees) { var (h, s, l) = Hsl; return FromHsl(h + degrees, s, l) with { A = A }; }
    public Rgba Mix(Rgba o, double t) => new(R + (o.R - R) * t, G + (o.G - G) * t, B + (o.B - B) * t, A + (o.A - A) * t);

    private static int B8(double v) => (int)Math.Round(Math.Clamp(v, 0, 255));

    public string Hex => A < 1 ? $"#{B8(R):X2}{B8(G):X2}{B8(B):X2}{B8(A * 255):X2}" : $"#{B8(R):X2}{B8(G):X2}{B8(B):X2}";

    public string Css => A < 1
        ? FormattableString.Invariant($"rgba({B8(R)}, {B8(G)}, {B8(B)}, {Math.Round(A, 2)})")
        : FormattableString.Invariant($"rgb({B8(R)}, {B8(G)}, {B8(B)})");

    public string HslCss
    {
        get
        {
            var (h, s, l) = Hsl;
            var body = FormattableString.Invariant($"{Math.Round(h)}, {Math.Round(s * 100)}%, {Math.Round(l * 100)}%");
            return A < 1 ? FormattableString.Invariant($"hsla({body}, {Math.Round(A, 2)})") : $"hsl({body})";
        }
    }

    public override string ToString() => Hex;
}

/// <summary>Colour conversions, contrast, palettes and CSS effect generators.</summary>
public static class ColorTools
{
    public const string Category = "Colour and CSS";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Px(double v) => v == 0 ? "0" : Fmt.N(v, 1) + "px";

    public static string Describe(Rgba c)
    {
        var (h, s, v) = c.Hsv;
        var (cy, m, y, k) = c.Cmyk;
        return Fmt.Report(("HEX", c.Hex), ("RGB", c.Css), ("HSL", c.HslCss),
            ("HSV", FormattableString.Invariant($"hsv({Math.Round(h)}, {Math.Round(s * 100)}%, {Math.Round(v * 100)}%)")),
            ("CMYK", FormattableString.Invariant($"cmyk({Math.Round(cy * 100)}%, {Math.Round(m * 100)}%, {Math.Round(y * 100)}%, {Math.Round(k * 100)}%)")),
            ("Luminance", Fmt.N(c.Luminance, 4)), ("Text on it", Rgba.Contrast(c, new Rgba(255, 255, 255)) >= Rgba.Contrast(c, new Rgba(0, 0, 0)) ? "white" : "black"));
    }

    public static string ContrastReport(Rgba text, Rgba background)
    {
        var bg = background.Over(new Rgba(255, 255, 255));
        var fg = text.Over(bg);
        var ratio = Rgba.Contrast(fg, bg);
        string Pass(double need) => ratio >= need ? "pass" : "fail";
        var rows = new List<(string, string)>
        {
            ("Contrast ratio", Fmt.N(ratio, 2) + ":1"),
            ("AA normal text (4.5:1)", Pass(4.5)), ("AA large text (3:1)", Pass(3)),
            ("AAA normal text (7:1)", Pass(7)), ("AAA large text (4.5:1)", Pass(4.5)), ("Buttons and icons (3:1)", Pass(3)),
        };
        if (ratio < 4.5) rows.Add(("Closest text colour that passes AA", Fix(fg, bg, 4.5).Hex));
        return Fmt.Report([.. rows]);
    }

    /// <summary>The text colour nearest to the one given, keeping its hue, that reaches the target ratio.</summary>
    public static Rgba Fix(Rgba text, Rgba background, double target)
    {
        var (_, _, l0) = text.Hsl;
        Rgba? best = null;
        var bestDistance = double.MaxValue;
        for (var step = 0; step <= 100; step++)
        {
            var l = step / 100.0;
            var c = text.WithLightness(l) with { A = 1 };
            if (Rgba.Contrast(c, background) >= target && Math.Abs(l - l0) < bestDistance) { best = c; bestDistance = Math.Abs(l - l0); }
        }
        return best ?? (background.Luminance > 0.18 ? new Rgba(0, 0, 0) : new Rgba(255, 255, 255));
    }

    public static List<Rgba> Palette(Rgba c, string harmony, int count) => harmony switch
    {
        "complementary" => [c, c.Rotate(180)],
        "analogous" => [c.Rotate(-30), c, c.Rotate(30)],
        "triadic" => [c, c.Rotate(120), c.Rotate(240)],
        "split-complementary" => [c, c.Rotate(150), c.Rotate(210)],
        "tetradic" => [c, c.Rotate(90), c.Rotate(180), c.Rotate(270)],
        "monochromatic" => Enumerable.Range(0, count).Select(i => c.WithLightness(0.15 + 0.7 * i / Math.Max(1, count - 1))).ToList(),
        "shades" => Enumerable.Range(0, count).Select(i => c.Mix(new Rgba(0, 0, 0), i / (double)count)).ToList(),
        "tints" => Enumerable.Range(0, count).Select(i => c.Mix(new Rgba(255, 255, 255), i / (double)count)).ToList(),
        _ => Scale(c),
    };

    /// <summary>A 50-950 scale like Tailwind's, built around the colour.</summary>
    public static List<Rgba> Scale(Rgba c)
    {
        double[] lightness = [0.97, 0.93, 0.86, 0.76, 0.64, 0.52, 0.43, 0.35, 0.27, 0.2, 0.13];
        return lightness.Select(l => c.WithLightness(l)).ToList();
    }

    private static readonly int[] ScaleSteps = [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950];

    public static string Shadow(double x, double y, double blur, double spread, Rgba color, bool inset) =>
        $"{(inset ? "inset " : "")}{Px(x)} {Px(y)} {Px(blur)}{(spread != 0 ? " " + Px(spread) : "")} {color.Css}";

    public static IEnumerable<ITool> All()
    {
        yield return new TextTool("color-tools", "Colour converter", Category, (t, _) => Describe(Rgba.Parse(t.Trim().Length == 0 ? "#3B82F6" : t)));
        yield return new GeneratorTool("color-converter", "Colour converter (fields)", Category, a => Describe(Rgba.Parse(a.Text("color"))),
            new ToolParam("color", "Colour", ParamType.Text, "#3B82F6"));
        yield return new GeneratorTool("contrast-checker", "Contrast checker", Category, a => ContrastReport(Rgba.Parse(a.Text("text")), Rgba.Parse(a.Text("background"))),
            new ToolParam("text", "Text colour", ParamType.Text, "#6B7280"), new ToolParam("background", "Background", ParamType.Text, "#FFFFFF"));

        yield return new GeneratorTool("palette-generator", "Palette generator", Category, a =>
        {
            var harmony = a.Choice("harmony");
            var colors = Palette(Rgba.Parse(a.Text("color")), harmony, a.Int("count"));
            var names = harmony == "scale" ? ScaleSteps.Select(s => s.ToString(Inv)).ToList() : Enumerable.Range(1, colors.Count).Select(i => i.ToString(Inv)).ToList();
            var prefix = TextTools.Slug(a.Text("name").Trim().Length == 0 ? "color" : a.Text("name"));
            return string.Join("\n", colors.Select(c => c.Hex)) + "\n\n:root {\n" +
                   string.Concat(colors.Select((c, i) => $"  --{prefix}-{names[i]}: {c.Hex};\n")) + "}";
        }, new ToolParam("color", "Base colour", ParamType.Text, "#3B82F6"),
           new ToolParam("harmony", "Kind", ParamType.Choice, "scale", ["scale", "complementary", "analogous", "triadic", "split-complementary", "tetradic", "monochromatic", "shades", "tints"]),
           new ToolParam("count", "How many (shades, tints, monochromatic)", ParamType.Number, "5", Min: 2, Max: 20),
           new ToolParam("name", "CSS variable name", ParamType.Text, "primary"));

        yield return new GeneratorTool("gradient-generator", "CSS gradient", Category, a =>
        {
            var colors = a.Text("colors").Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Rgba.Parse).ToList();
            if (colors.Count < 2) throw new ToolException("Give at least two colours, separated by commas.");
            var stops = string.Join(", ", colors.Select((c, i) => $"{(c.A < 1 ? c.Css : c.Hex)} {Fmt.N(100.0 * i / (colors.Count - 1), 1)}%"));
            var css = a.Choice("type") switch
            {
                "radial" => $"radial-gradient(circle at center, {stops})",
                "conic" => $"conic-gradient(from {Fmt.N(a.Number("angle"), 1)}deg, {stops})",
                _ => $"linear-gradient({Fmt.N(a.Number("angle"), 1)}deg, {stops})",
            };
            return $"background: {colors[0].Hex};\nbackground: {css};";
        }, new ToolParam("colors", "Colours (comma separated)", ParamType.Text, "#6366F1, #EC4899"),
           new ToolParam("type", "Type", ParamType.Choice, "linear", ["linear", "radial", "conic"]),
           new ToolParam("angle", "Angle (deg)", ParamType.Number, "135", Min: 0, Max: 360));

        yield return new GeneratorTool("css-shadow", "Box shadow", Category, a =>
        {
            var color = Rgba.Parse(a.Text("color")) with { A = a.Number("opacity") / 100 };
            return $"box-shadow: {Shadow(a.Number("x"), a.Number("y"), a.Number("blur"), a.Number("spread"), color, a.Bool("inset"))};";
        }, new ToolParam("x", "Across (px)", ParamType.Number, "0", Min: -200, Max: 200), new ToolParam("y", "Down (px)", ParamType.Number, "10", Min: -200, Max: 200),
           new ToolParam("blur", "Blur (px)", ParamType.Number, "30", Min: 0, Max: 300), new ToolParam("spread", "Spread (px)", ParamType.Number, "-5", Min: -200, Max: 200),
           new ToolParam("color", "Colour", ParamType.Text, "#000000"), new ToolParam("opacity", "Opacity (%)", ParamType.Number, "25", Min: 0, Max: 100),
           new ToolParam("inset", "Inside", ParamType.Bool, "false"));

        yield return new GeneratorTool("text-shadow-generator", "Text shadow", Category, a =>
        {
            var color = Rgba.Parse(a.Text("color")) with { A = a.Number("opacity") / 100 };
            return $"text-shadow: {Px(a.Number("x"))} {Px(a.Number("y"))} {Px(a.Number("blur"))} {color.Css};";
        }, new ToolParam("x", "Across (px)", ParamType.Number, "2", Min: -100, Max: 100), new ToolParam("y", "Down (px)", ParamType.Number, "2", Min: -100, Max: 100),
           new ToolParam("blur", "Blur (px)", ParamType.Number, "4", Min: 0, Max: 100), new ToolParam("color", "Colour", ParamType.Text, "#000000"),
           new ToolParam("opacity", "Opacity (%)", ParamType.Number, "40", Min: 0, Max: 100));

        yield return new GeneratorTool("border-radius", "Border radius", Category, a =>
        {
            var unit = a.Choice("unit");
            string V(string n) => a.Number(n) == 0 ? "0" : Fmt.N(a.Number(n), 1) + unit;
            var all = new[] { V("topLeft"), V("topRight"), V("bottomRight"), V("bottomLeft") };
            var value = all.Distinct().Count() == 1 ? all[0] : all[0] == all[2] && all[1] == all[3] ? $"{all[0]} {all[1]}" : string.Join(" ", all);
            return $"border-radius: {value};";
        }, new ToolParam("topLeft", "Top left", ParamType.Number, "16", Min: 0, Max: 1000), new ToolParam("topRight", "Top right", ParamType.Number, "16", Min: 0, Max: 1000),
           new ToolParam("bottomRight", "Bottom right", ParamType.Number, "16", Min: 0, Max: 1000), new ToolParam("bottomLeft", "Bottom left", ParamType.Number, "16", Min: 0, Max: 1000),
           new ToolParam("unit", "Unit", ParamType.Choice, "px", ["px", "%", "rem"]));

        yield return new GeneratorTool("glassmorphism-generator", "Glass effect", Category, a =>
        {
            var c = Rgba.Parse(a.Text("color"));
            var fill = c with { A = a.Number("transparency") / 100 };
            var border = c with { A = Math.Min(1, a.Number("transparency") / 100 + 0.1) };
            var blur = Px(a.Number("blur"));
            return $"background: {fill.Css};\nborder-radius: {Px(a.Number("radius"))};\nbox-shadow: 0 4px 30px rgba(0, 0, 0, 0.1);\n" +
                   $"backdrop-filter: blur({blur});\n-webkit-backdrop-filter: blur({blur});\nborder: 1px solid {border.Css};";
        }, new ToolParam("color", "Colour", ParamType.Text, "#FFFFFF"), new ToolParam("transparency", "Fill (%)", ParamType.Number, "20", Min: 0, Max: 100),
           new ToolParam("blur", "Blur (px)", ParamType.Number, "10", Min: 0, Max: 50), new ToolParam("radius", "Corner radius (px)", ParamType.Number, "16", Min: 0, Max: 200));

        yield return new GeneratorTool("neumorphism-generator", "Soft UI (neumorphism)", Category, a =>
        {
            var c = Rgba.Parse(a.Text("color")) with { A = 1 };
            var intensity = a.Number("intensity") / 100;
            var (_, _, l) = c.Hsl;
            var dark = c.WithLightness(l - intensity);
            var light = c.WithLightness(l + intensity);
            double d = a.Number("distance"), blur = a.Number("blur");
            var shape = a.Choice("shape");
            var background = shape switch
            {
                "concave" => $"linear-gradient(145deg, {c.WithLightness(l - intensity / 3).Hex}, {c.WithLightness(l + intensity / 3).Hex})",
                "convex" => $"linear-gradient(145deg, {c.WithLightness(l + intensity / 3).Hex}, {c.WithLightness(l - intensity / 3).Hex})",
                _ => c.Hex,
            };
            var inset = shape == "pressed" ? "inset " : "";
            return $"border-radius: {Px(a.Number("radius"))};\nbackground: {background};\n" +
                   $"box-shadow: {inset}{Px(d)} {Px(d)} {Px(blur)} {dark.Hex},\n            {inset}{Px(-d)} {Px(-d)} {Px(blur)} {light.Hex};";
        }, new ToolParam("color", "Colour", ParamType.Text, "#E0E5EC"), new ToolParam("distance", "Distance (px)", ParamType.Number, "10", Min: 1, Max: 50),
           new ToolParam("blur", "Blur (px)", ParamType.Number, "20", Min: 0, Max: 100), new ToolParam("intensity", "Intensity (%)", ParamType.Number, "15", Min: 1, Max: 50),
           new ToolParam("radius", "Corner radius (px)", ParamType.Number, "24", Min: 0, Max: 200),
           new ToolParam("shape", "Shape", ParamType.Choice, "flat", ["flat", "concave", "convex", "pressed"]));
    }
}
