using System.Windows;
using System.Windows.Media;

namespace Recast.Windows;

/// <summary>The design's colours for the parts Windows draws itself. The same values as web/src/index.css.</summary>
internal sealed record Theme(bool Dark, string Canvas, string Surface, string Sunken, string TrayTop, string TrayBottom, string Tile, string Ink, string Ink2, string Ink3,
    string Inverse, string Line, string Line2, string Rim, string Brand, string OkSoft, string Fresh, string BadText, string OnFoil, string Glow, string[] Foil, Dictionary<string, string> Kinds)
{
    private static readonly Dictionary<string, string> Light = new() { ["image"] = "#22b8f0", ["pdf"] = "#ff4b3e", ["video"] = "#6a3bff", ["audio"] = "#ff4fa0", ["doc"] = "#3a6bff", ["data"] = "#10b37f", ["archive"] = "#f5a20a", ["other"] = "#8a84a0" };
    private static readonly Dictionary<string, string> Night = new() { ["image"] = "#4ccbff", ["pdf"] = "#ff6a5e", ["video"] = "#9c7bff", ["audio"] = "#ff78b6", ["doc"] = "#6a8dff", ["data"] = "#3fe0b0", ["archive"] = "#ffc24a", ["other"] = "#8a84a0" };

    public static Theme Of(string look, string mode) => (look, mode) switch
    {
        ("liquid", "dark") => new(true, "#07080d", "#10121a", "#232838", "#F51E2233", "#F51A1F33", "#D1202438", "#f2f3f7", "#a2a7b8", "#7f8599", "#0b0d14", "#14ffffff", "#21ffffff", "#1Fffffff", "#4862ff", "#2934d399", "#244fd0ff", "#ff8b8f", "#0b0d14", "#5b76ff", ["#33c9ff", "#5fe3c4", "#a0ec90", "#d4f25a"], Night),
        ("liquid", _) => new(false, "#f3f0e8", "#ffffff", "#e9e5da", "#F7F9FAFE", "#F7EAF0FC", "#CCffffff", "#0b0d14", "#565a68", "#8a8d99", "#ffffff", "#120b0d14", "#1F0b0d14", "#B3ffffff", "#2b4cff", "#1F16a864", "#1F2ec5ff", "#c62a30", "#0b0d14", "#2b4cff", ["#2ec5ff", "#7ce8d2", "#a8ed96", "#d4f25a"], Light),
        (_, "dark") => new(true, "#0c0716", "#150e24", "#2a2140", "#F52B2045", "#F5251A40", "#C7251b3e", "#f4f0ff", "#a99fc2", "#8b81a5", "#140b26", "#14ffffff", "#21ffffff", "#1Fffffff", "#7a50ff", "#2934d399", "#246ff2c9", "#ff8b8f", "#140b26", "#8b63ff", ["#ff8ec4", "#a48bff", "#5fe3c4", "#ffd86b"], Night),
        _ => new(false, "#eeedf3", "#ffffff", "#e4e2ec", "#F7F9F6FE", "#F7F3ECFB", "#CCffffff", "#140b26", "#5e5672", "#9a93ab", "#ffffff", "#12140b26", "#1F140b26", "#B3ffffff", "#6a3bff", "#1F16a864", "#293fe0b0", "#c62a30", "#140b26", "#8b63ff", ["#ffb8d9", "#c9b8ff", "#a8f0e0", "#fff0b3"], Light),
    };

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }

    /// <summary>The foil gradient, top right to bottom left, or left to right.</summary>
    public Brush FoilBrush(bool across = false)
    {
        var b = new LinearGradientBrush { StartPoint = across ? new Point(0, 0) : new Point(1, 0), EndPoint = across ? new Point(1, 0) : new Point(0, 1) };
        for (var i = 0; i < 4; i++) b.GradientStops.Add(new GradientStop(C(Foil[i]), i / 3.0));
        b.Freeze();
        return b;
    }
    public Brush Kind(string? kind) => B(Kinds.GetValueOrDefault(kind ?? "", Kinds["other"]));
}
