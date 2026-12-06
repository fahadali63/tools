using System.Globalization;
using System.Text;

namespace Tools.Core.Toolkit;

/// <summary>Unit converters (length, weight, temperature and more) and design-size helpers.</summary>
public static class UnitTools
{
    public const string Category = "Units";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Each unit's size in the group's base unit (metre, kilogram, litre, square metre, m/s, byte, second, joule, pascal).</summary>
    public static readonly Dictionary<string, (string Unit, string Name, double Factor)[]> Groups = new()
    {
        ["length"] =
        [
            ("mm", "millimetres", 0.001), ("cm", "centimetres", 0.01), ("m", "metres", 1), ("km", "kilometres", 1000), ("in", "inches", 0.0254),
            ("ft", "feet", 0.3048), ("yd", "yards", 0.9144), ("mi", "miles", 1609.344), ("nmi", "nautical miles", 1852), ("um", "micrometres", 1e-6),
        ],
        ["weight"] =
        [
            ("mg", "milligrams", 1e-6), ("g", "grams", 0.001), ("kg", "kilograms", 1), ("t", "tonnes", 1000), ("oz", "ounces", 0.028349523125),
            ("lb", "pounds", 0.45359237), ("st", "stone", 6.35029318), ("ton-us", "US tons", 907.18474), ("ton-uk", "UK tons", 1016.0469088), ("ct", "carats", 0.0002),
        ],
        ["volume"] =
        [
            ("ml", "millilitres", 0.001), ("l", "litres", 1), ("m3", "cubic metres", 1000), ("tsp", "US teaspoons", 0.00492892159375),
            ("tbsp", "US tablespoons", 0.01478676478125), ("floz", "US fluid ounces", 0.0295735295625), ("cup", "US cups", 0.2365882365),
            ("pt", "US pints", 0.473176473), ("qt", "US quarts", 0.946352946), ("gal", "US gallons", 3.785411784),
            ("floz-uk", "UK fluid ounces", 0.0284130625), ("pt-uk", "UK pints", 0.56826125), ("gal-uk", "UK gallons", 4.54609),
            ("in3", "cubic inches", 0.016387064), ("ft3", "cubic feet", 28.316846592),
        ],
        ["area"] =
        [
            ("mm2", "square millimetres", 1e-6), ("cm2", "square centimetres", 1e-4), ("m2", "square metres", 1), ("ha", "hectares", 1e4),
            ("km2", "square kilometres", 1e6), ("in2", "square inches", 0.00064516), ("ft2", "square feet", 0.09290304),
            ("yd2", "square yards", 0.83612736), ("acre", "acres", 4046.8564224), ("mi2", "square miles", 2589988.110336),
        ],
        ["speed"] =
        [
            ("m/s", "metres per second", 1), ("km/h", "kilometres per hour", 1 / 3.6), ("mph", "miles per hour", 0.44704),
            ("knot", "knots", 1852 / 3600.0), ("ft/s", "feet per second", 0.3048), ("mach", "mach (sea level)", 340.29),
        ],
        ["bytes"] =
        [
            ("bit", "bits", 0.125), ("B", "bytes", 1), ("KB", "kilobytes", 1e3), ("MB", "megabytes", 1e6), ("GB", "gigabytes", 1e9),
            ("TB", "terabytes", 1e12), ("PB", "petabytes", 1e15), ("KiB", "kibibytes", 1024), ("MiB", "mebibytes", 1048576),
            ("GiB", "gibibytes", 1073741824), ("TiB", "tebibytes", 1099511627776),
        ],
        ["time"] =
        [
            ("ms", "milliseconds", 0.001), ("s", "seconds", 1), ("min", "minutes", 60), ("h", "hours", 3600), ("day", "days", 86400),
            ("week", "weeks", 604800), ("month", "months (average)", 2629746), ("year", "years (average)", 31556952),
        ],
        ["energy"] =
        [
            ("J", "joules", 1), ("kJ", "kilojoules", 1000), ("cal", "calories", 4.184), ("kcal", "kilocalories", 4184), ("Wh", "watt-hours", 3600),
            ("kWh", "kilowatt-hours", 3.6e6), ("BTU", "BTU", 1055.05585262), ("eV", "electronvolts", 1.602176634e-19),
        ],
        ["pressure"] =
        [
            ("Pa", "pascals", 1), ("kPa", "kilopascals", 1000), ("bar", "bar", 1e5), ("psi", "psi", 6894.757293168),
            ("atm", "atmospheres", 101325), ("mmHg", "mmHg", 133.322387415),
        ],
    };

    public static double Convert(string group, double value, string from, string to)
    {
        if (group == "temperature") return FromKelvin(ToKelvin(value, from), to);
        return value * Unit(group, from).Factor / Unit(group, to).Factor;
    }

    private static (string Unit, string Name, double Factor) Unit(string group, string unit)
    {
        var u = unit.Trim();
        return Groups[group].FirstOrDefault(x => x.Unit == u || x.Name == u.ToLowerInvariant())
               is { Unit: not null } found
            ? found
            : Groups[group].FirstOrDefault(x => string.Equals(x.Unit, u, StringComparison.OrdinalIgnoreCase)) is { Unit: not null } loose
                ? loose
                : throw new ToolException($"Unknown {group} unit \"{unit}\". Use one of: {string.Join(", ", Groups[group].Select(x => x.Unit))}.");
    }

    private static readonly string[] Temps = ["C", "F", "K", "R"];

    private static double ToKelvin(double v, string unit) => unit.Trim().ToUpperInvariant() switch
    {
        "C" => v + 273.15, "F" => (v - 32) * 5 / 9 + 273.15, "K" => v, "R" => v * 5 / 9,
        _ => throw new ToolException("Temperature units are C, F, K and R."),
    };

    private static double FromKelvin(double k, string unit) => unit.Trim().ToUpperInvariant() switch
    {
        "C" => k - 273.15, "F" => (k - 273.15) * 9 / 5 + 32, "K" => k, "R" => k * 9 / 5,
        _ => throw new ToolException("Temperature units are C, F, K and R."),
    };

    /// <summary>The value in every unit of its group.</summary>
    public static string Table(string group, double value, string from)
    {
        if (group == "temperature")
        {
            if (ToKelvin(value, from) < 0) throw new ToolException("That is below absolute zero.");
            return string.Join("\n", new[] { ("C", "°C"), ("F", "°F"), ("K", "K"), ("R", "°R") }.Select(t => $"{Fmt.N(Convert(group, value, from, t.Item1), 4)} {t.Item2}"));
        }
        return string.Join("\n", Groups[group].Select(u => $"{Fmt.N(Convert(group, value, from, u.Unit), 8)} {u.Unit} ({u.Name})"));
    }

    public static IEnumerable<ITool> All()
    {
        var groups = new[] { "length", "weight", "temperature", "volume", "area", "speed", "bytes", "time", "energy", "pressure" };
        yield return new GeneratorTool("unit-converter", "Unit converter", Category, a =>
        {
            var group = a.Choice("type");
            var to = a.Text("to").Trim();
            return to.Length == 0
                ? Table(group, a.Number("value"), a.Text("from"))
                : $"{Fmt.N(a.Number("value"), 8)} {a.Text("from").Trim()} = {Fmt.N(Convert(group, a.Number("value"), a.Text("from"), to), 8)} {to}";
        }, new ToolParam("type", "Kind", ParamType.Choice, "length", groups), new ToolParam("value", "Value", ParamType.Number, "1"),
           new ToolParam("from", "From unit", ParamType.Text, "m"), new ToolParam("to", "To unit (blank = all)"));

        foreach (var (id, group, from, value) in new[]
                 {
                     ("length-converter", "length", "m", "1"), ("weight-converter", "weight", "kg", "1"), ("temperature-converter", "temperature", "C", "20"),
                     ("volume-converter", "volume", "l", "1"), ("area-converter", "area", "m2", "100"), ("speed-converter", "speed", "km/h", "100"),
                     ("bytes-converter", "bytes", "MB", "1"),
                 })
        {
            var units = group == "temperature" ? Temps : Groups[group].Select(u => u.Unit).ToArray();
            yield return new GeneratorTool(id, $"{CultureInfo.InvariantCulture.TextInfo.ToTitleCase(group)} converter", Category,
                a => Table(group, a.Number("value"), a.Choice("from")),
                new ToolParam("value", "Value", ParamType.Number, value), new ToolParam("from", "Unit", ParamType.Choice, from, units));
        }

        yield return new GeneratorTool("px-to-rem", "PX to REM", Category, a =>
        {
            double px = a.Number("px"), root = a.Number("root");
            return Fmt.Report(("rem", Fmt.N(px / root, 4) + "rem"), ("em (same parent size)", Fmt.N(px / root, 4) + "em"), ("pt", Fmt.N(px * 0.75, 3) + "pt"),
                ($"{Fmt.N(a.Number("rem"), 4)}rem in px", Fmt.N(a.Number("rem") * root, 2) + "px"));
        }, new ToolParam("px", "Pixels", ParamType.Number, "24", Min: 0), new ToolParam("root", "Root font size (px)", ParamType.Number, "16", Min: 1),
           new ToolParam("rem", "Also convert REM to px", ParamType.Number, "1.5", Min: 0));

        yield return new GeneratorTool("aspect-ratio", "Aspect ratio", Category, a =>
        {
            double w = a.Number("width"), h = a.Number("height"), nw = a.Number("newWidth");
            if (w <= 0 || h <= 0) throw new ToolException("Type a width and a height.");
            var g = Gcd((long)Math.Round(w), (long)Math.Round(h));
            var rows = new List<(string, string)> { ("Ratio", $"{Math.Round(w) / g}:{Math.Round(h) / g}"), ("As a number", Fmt.N(w / h, 4)) };
            if (nw > 0) rows.Add(($"Height at width {Fmt.N(nw, 0)}", Fmt.N(nw * h / w, 2)));
            return Fmt.Report([.. rows]);
        }, new ToolParam("width", "Width", ParamType.Number, "1920", Min: 0), new ToolParam("height", "Height", ParamType.Number, "1080", Min: 0),
           new ToolParam("newWidth", "New width (optional)", ParamType.Number, "1280", Min: 0));

        yield return new GeneratorTool("dpi-calculator", "Screen PPI and print size", Category, a =>
        {
            double w = a.Number("width"), h = a.Number("height"), diagonal = a.Number("diagonal"), dpi = a.Number("dpi");
            var rows = new List<(string, string)>();
            if (diagonal > 0) rows.Add(("Screen density", $"{Fmt.N(Math.Sqrt(w * w + h * h) / diagonal, 1)} PPI"));
            if (dpi > 0) rows.Add(($"Print size at {Fmt.N(dpi, 0)} DPI", $"{Fmt.N(w / dpi, 2)} x {Fmt.N(h / dpi, 2)} in ({Fmt.N(w / dpi * 2.54, 1)} x {Fmt.N(h / dpi * 2.54, 1)} cm)"));
            rows.Add(("Megapixels", Fmt.N(w * h / 1e6, 2)));
            return Fmt.Report([.. rows]);
        }, new ToolParam("width", "Width (px)", ParamType.Number, "2560", Min: 1), new ToolParam("height", "Height (px)", ParamType.Number, "1440", Min: 1),
           new ToolParam("diagonal", "Screen diagonal (inches, optional)", ParamType.Number, "27", Min: 0), new ToolParam("dpi", "Print DPI (optional)", ParamType.Number, "300", Min: 0));

        yield return new GeneratorTool("resolution-calculator", "Pixels needed for a print", Category, a =>
        {
            double w = a.Number("width"), h = a.Number("height"), dpi = a.Number("dpi");
            var inch = a.Choice("unit") == "cm" ? 1 / 2.54 : 1;
            var (pw, ph) = (Math.Ceiling(w * inch * dpi), Math.Ceiling(h * inch * dpi));
            return Fmt.Report(("Pixels needed", $"{Fmt.N(pw, 0)} x {Fmt.N(ph, 0)}"), ("Megapixels", Fmt.N(pw * ph / 1e6, 1)));
        }, new ToolParam("width", "Print width", ParamType.Number, "6", Min: 0), new ToolParam("height", "Print height", ParamType.Number, "4", Min: 0),
           new ToolParam("unit", "Unit", ParamType.Choice, "in", ["in", "cm"]), new ToolParam("dpi", "DPI", ParamType.Number, "300", Min: 1));

        yield return new GeneratorTool("viewport-calculator", "Viewport units", Category, a =>
        {
            double px = a.Number("px"), vw = a.Number("viewport");
            return Fmt.Report(($"{Fmt.N(px, 2)}px", Fmt.N(px / vw * 100, 4) + "vw"), ($"{Fmt.N(a.Number("vw"), 2)}vw", Fmt.N(a.Number("vw") * vw / 100, 2) + "px"));
        }, new ToolParam("px", "Pixels", ParamType.Number, "48", Min: 0), new ToolParam("viewport", "Viewport width (px)", ParamType.Number, "1440", Min: 1),
           new ToolParam("vw", "Also convert vw", ParamType.Number, "5", Min: 0));

        yield return new GeneratorTool("grid-calculator", "Grid calculator", Category, a =>
        {
            double width = a.Number("width"), gutter = a.Number("gutter"), margin = a.Number("margin");
            var cols = a.Int("columns");
            var col = (width - 2 * margin - gutter * (cols - 1)) / cols;
            if (col <= 0) throw new ToolException("The gutters and margins don't leave room for the columns.");
            var sb = new StringBuilder(Fmt.Report(("Column width", Fmt.N(col, 2) + "px"), ("Content width", Fmt.N(width - 2 * margin, 2) + "px")));
            sb.Append("\n\nSpans:");
            for (var n = 1; n <= cols; n++) sb.Append(CultureInfo.InvariantCulture, $"\n{n} column{(n > 1 ? "s" : "")}: {Fmt.N(col * n + gutter * (n - 1), 2)}px");
            return sb.ToString();
        }, new ToolParam("width", "Container width (px)", ParamType.Number, "1200", Min: 1), new ToolParam("columns", "Columns", ParamType.Number, "12", Min: 1, Max: 48),
           new ToolParam("gutter", "Gutter (px)", ParamType.Number, "24", Min: 0), new ToolParam("margin", "Outer margin (px)", ParamType.Number, "0", Min: 0));

        yield return new GeneratorTool("type-scale", "Type scale", Category, a =>
        {
            double b = a.Number("base"), r = double.Parse(a.Choice("ratio").Split(' ')[0], Inv);
            var names = new[] { "h1", "h2", "h3", "h4", "h5", "h6", "body", "small", "tiny" };
            var steps = new[] { 6, 5, 4, 3, 2, 1, 0, -1, -2 };
            return string.Join("\n", names.Zip(steps, (n, s) => $"{n}: {Fmt.N(b * Math.Pow(r, s), 2)}px / {Fmt.N(b * Math.Pow(r, s) / 16, 4)}rem"));
        }, new ToolParam("base", "Body size (px)", ParamType.Number, "16", Min: 6, Max: 64),
           new ToolParam("ratio", "Ratio", ParamType.Choice, "1.25 major third", ["1.067 minor second", "1.125 major second", "1.2 minor third", "1.25 major third", "1.333 perfect fourth", "1.414 augmented fourth", "1.5 perfect fifth", "1.618 golden ratio"]));

        foreach (var (id, name) in new[] { ("clamp-generator", "CSS clamp() generator"), ("responsive-font-calculator", "Responsive font size") })
            yield return new GeneratorTool(id, name, Category, a =>
            {
                double minSize = a.Number("minSize"), maxSize = a.Number("maxSize"), minVw = a.Number("minViewport"), maxVw = a.Number("maxViewport"), root = 16;
                if (maxVw <= minVw) throw new ToolException("The largest screen must be wider than the smallest.");
                var slope = (maxSize - minSize) / (maxVw - minVw);
                var intercept = minSize - slope * minVw;
                return $"clamp({Fmt.N(minSize / root, 4)}rem, {Fmt.N(intercept / root, 4)}rem + {Fmt.N(slope * 100, 4)}vw, {Fmt.N(maxSize / root, 4)}rem)";
            }, new ToolParam("minSize", "Smallest size (px)", ParamType.Number, "16", Min: 0), new ToolParam("maxSize", "Largest size (px)", ParamType.Number, "24", Min: 0),
               new ToolParam("minViewport", "On screens from (px)", ParamType.Number, "360", Min: 0), new ToolParam("maxViewport", "To (px)", ParamType.Number, "1440", Min: 1));

        yield return new GeneratorTool("spacing-calculator", "Spacing scale", Category, a =>
        {
            var b = a.Number("base");
            return string.Join("\n", new[] { 0.25, 0.5, 0.75, 1, 1.5, 2, 3, 4, 6, 8 }.Select((m, i) => $"space-{i + 1}: {Fmt.N(b * m, 2)}px / {Fmt.N(b * m / 16, 4)}rem"));
        }, new ToolParam("base", "Base unit (px)", ParamType.Number, "16", Min: 1, Max: 64));
    }

    private static long Gcd(long a, long b) { while (b != 0) (a, b) = (b, a % b); return Math.Max(1, Math.Abs(a)); }
}
