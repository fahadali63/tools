using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace HaloConvert;

/// <summary>The HaloConvert design tokens: Ember Iris accent on dark graphite glass.</summary>
public static class Halo
{
    public static readonly FontFamily Font = new("fonts:Inter#Inter");

    public static readonly Color Ink = Color.Parse("#07070B");
    public static readonly Color Apricot = Color.Parse("#FFB86B");
    public static readonly Color Rose = Color.Parse("#F5677E");
    public static readonly Color EmberRose = Color.Parse("#F36A7E");
    public static readonly Color Iris = Color.Parse("#9B6BFF");
    public static readonly Color Petal = Color.Parse("#FFB4A2");
    public static readonly Color Green = Color.Parse("#30D158");
    public static readonly Color Red = Color.Parse("#FF453A");

    public static IBrush White(double opacity) => new SolidColorBrush(Colors.White, opacity);
    public static IBrush Solid(string hex, double opacity = 1) => new SolidColorBrush(Color.Parse(hex), opacity);

    /// <summary>Apricot → rose → violet, at 135°.</summary>
    public static LinearGradientBrush Ember() => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Apricot, 0), new GradientStop(Rose, 0.5), new GradientStop(Iris, 1) },
    };

    /// <summary>The lighter gradient used for accent text.</summary>
    public static LinearGradientBrush EmberText() => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.2, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.Parse("#FFC98A"), 0), new GradientStop(Color.Parse("#FF8A9B"), 0.45), new GradientStop(Color.Parse("#B794FF"), 1) },
    };

    /// <summary>Glass: a dim graphite fill with a white sheen that fades downwards.</summary>
    public static IBrush Glass(double tint = 0.46, double top = 0.13, double bottom = 0.04) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Blend(Color.FromArgb((byte)(tint * 255), 32, 32, 40), top), 0),
            new GradientStop(Blend(Color.FromArgb((byte)(tint * 255), 32, 32, 40), bottom), 0.6),
            new GradientStop(Blend(Color.FromArgb((byte)(tint * 255), 32, 32, 40), bottom), 1),
        },
    };

    /// <summary>The denser glass used for window panes.</summary>
    public static IBrush Pane() => Glass(0.62, 0.08, 0.02);

    // Lays white over a translucent colour, as the CSS gradient over rgba does.
    private static Color Blend(Color c, double white)
    {
        var a = c.A / 255.0;
        var outA = white + a * (1 - white);
        byte Ch(byte v) => (byte)Math.Round((255 * white + v * a * (1 - white)) / outA);
        return Color.FromArgb((byte)Math.Round(outA * 255), Ch(c.R), Ch(c.G), Ch(c.B));
    }

    public static readonly IBrush Rim = new SolidColorBrush(Colors.White, 0.1);

    private static readonly Dictionary<string, string> FormatColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pdf"] = "#FF453A", ["docx"] = "#5E8BFF", ["doc"] = "#5E8BFF", ["odt"] = "#5E8BFF", ["rtf"] = "#5E8BFF",
        ["zip"] = "#8E8E93", ["tgz"] = "#8E8E93", ["tar"] = "#8E8E93", ["7z"] = "#8E8E93", ["gz"] = "#8E8E93",
        ["mp3"] = "#FF375F", ["wav"] = "#FF375F", ["flac"] = "#FF375F", ["m4a"] = "#FF375F", ["ogg"] = "#FF375F", ["opus"] = "#FF375F",
        ["mp4"] = "#BF5AF2", ["mov"] = "#BF5AF2", ["webm"] = "#BF5AF2", ["mkv"] = "#BF5AF2", ["avi"] = "#BF5AF2",
        ["svg"] = "#FF9F0A", ["epub"] = "#30D158", ["txt"] = "#98989D", ["md"] = "#98989D", ["html"] = "#FF9F0A",
        ["png"] = "#64D2FF", ["jpg"] = "#64D2FF", ["jpeg"] = "#64D2FF", ["bmp"] = "#64D2FF", ["gif"] = "#64D2FF", ["tiff"] = "#64D2FF",
        ["webp"] = "#5E5CE6", ["avif"] = "#5E5CE6", ["heic"] = "#FFD60A",
        ["json"] = "#FFD60A", ["yaml"] = "#FFD60A", ["csv"] = "#30D158", ["xlsx"] = "#30D158",
    };

    public static Color FormatColor(string ext) =>
        Color.Parse(FormatColors.GetValueOrDefault(ext.TrimStart('.'), "#8E8E93"));
}

/// <summary>Small helpers that keep the code-built views short.</summary>
public static class Ui
{
    public static TextBlock Text(string text, double size = 13, FontWeight weight = FontWeight.Normal, double opacity = 1,
        TextWrapping wrap = TextWrapping.NoWrap) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = Halo.White(opacity),
        TextWrapping = wrap,
        TextTrimming = wrap == TextWrapping.NoWrap ? TextTrimming.CharacterEllipsis : TextTrimming.None,
    };

    public static TextBlock Caption(string text) => Text(text.ToUpperInvariant(), 11, FontWeight.SemiBold, 0.45);

    public static TextBlock Mono(string text, double size = 12, double opacity = 0.85) => new()
    {
        Text = text,
        FontSize = size,
        FontFamily = new FontFamily("Cascadia Mono, Consolas, JetBrains Mono, Menlo, monospace"),
        Foreground = Halo.White(opacity),
    };

    public static StackPanel Row(double spacing, params Control[] children)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    public static StackPanel Column(double spacing, params Control[] children)
    {
        var s = new StackPanel { Spacing = spacing };
        foreach (var c in children) s.Children.Add(c);
        return s;
    }

    /// <summary>A glass card with a faint rim.</summary>
    public static Border Card(Control child, double padding = 16, double radius = 14) => new()
    {
        Background = Halo.Glass(0.35, 0.075, 0.025),
        BorderBrush = Halo.Rim,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(radius),
        Padding = new Thickness(padding),
        Child = child,
    };

    /// <summary>A coloured format chip, like "PNG".</summary>
    public static Border Chip(string ext, double size = 10.5)
    {
        var color = Halo.FormatColor(ext);
        return new Border
        {
            Background = new SolidColorBrush(color, 0.18),
            BorderBrush = new SolidColorBrush(color, 0.45),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 1.5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = ext.TrimStart('.').ToUpperInvariant(),
                FontSize = size,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(color),
            },
        };
    }

    /// <summary>A status dot with a label ("● Ready").</summary>
    public static StackPanel Status(string text, Color color) => Row(6,
        new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(color) },
        new TextBlock { Text = text, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(color) });

    public static Button Primary(string text, Action? click = null)
    {
        var b = new Button { Content = text, Classes = { "primary" } };
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    public static Button Button(string text, Action? click = null)
    {
        var b = new Button { Content = text };
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    public static Button Ghost(string text, Action? click = null)
    {
        var b = new Button { Content = text, Classes = { "ghost" } };
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    public static string Size(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes} B" : $"{v:0.#} {units[u]}";
    }
}
