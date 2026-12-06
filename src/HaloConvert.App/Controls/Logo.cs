using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace HaloConvert.Controls;

/// <summary>The HaloConvert mark: eight slices with one lifted Ember slice and a white centre dot.</summary>
public sealed class LogoMark : Control
{
    private const int Segments = 8, ActiveSlice = 2;
    private const double R0 = 22, R1 = 40, PadDeg = 3.2, CornerR = 2.6, LiftR = 4, Dot = 7;

    public double Size { get; set; } = 40;

    /// <summary>When set, every slice is dim except the highlighted one (used while busy).</summary>
    public int Highlight { get; set; } = ActiveSlice;

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext ctx)
    {
        var k = Size / 100;
        using var _ = ctx.PushTransform(Matrix.CreateScale(k, k));
        var step = 360.0 / Segments;
        var rest = new SolidColorBrush(Colors.White, 0.3);
        var ember = Halo.Ember();
        for (var i = 0; i < Segments; i++)
        {
            var on = i == Highlight;
            var shift = on ? Radial.Polar(0, 0, LiftR, i * step) : new Point(0, 0);
            var g = Radial.Sector(50 + shift.X, 50 + shift.Y, R0, R1, i * step - step / 2 + PadDeg, (i + 1) * step - step / 2 - PadDeg, CornerR);
            ctx.DrawGeometry(on ? ember : rest, null, g);
        }
        ctx.DrawEllipse(Brushes.White, null, new Point(50, 50), Dot, Dot);
    }
}

/// <summary>Deep graphite with slow coloured light behind the glass, like the design's ambient background.</summary>
public sealed class Ambient : Control
{
    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        ctx.FillRectangle(new SolidColorBrush(Halo.Ink), r);
        Orb(ctx, r, 0.15, -0.05, 0.55, "#5A2D82", 0.55);
        Orb(ctx, r, 0.95, 0.05, 0.45, "#203A7A", 0.5);
        Orb(ctx, r, 0.85, 1.05, 0.55, "#FF9664", 0.22);
        Orb(ctx, r, 0.05, 0.9, 0.45, "#1D7C86", 0.35);
        Orb(ctx, r, 0.5, 0.45, 0.4, "#D65A82", 0.12);
    }

    private static void Orb(DrawingContext ctx, Rect r, double x, double y, double radius, string hex, double opacity)
    {
        var color = Color.Parse(hex);
        var brush = new RadialGradientBrush
        {
            Center = new RelativePoint(x, y, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(x, y, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(radius, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(radius * r.Width / Math.Max(1, r.Height), RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb((byte)(opacity * 255), color.R, color.G, color.B), 0), new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1) },
        };
        ctx.FillRectangle(brush, r);
    }
}

/// <summary>The app icon: the mark on a graphite tile with an ember glow (drawn on a 1024 grid).</summary>
public sealed class AppIcon : Control
{
    public double Size { get; set; } = 256;
    /// <summary>Margin around the tile on the 1024 grid (the design uses 100 for macOS; Windows icons fill more).</summary>
    public double Inset { get; set; } = 40;

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    public override void Render(DrawingContext ctx)
    {
        var k = Size / 1024;
        using var _ = ctx.PushTransform(Matrix.CreateScale(k, k));
        var body = new Rect(Inset, Inset, 1024 - 2 * Inset, 1024 - 2 * Inset);
        var radius = body.Width * 185 / 824;
        var tile = new RoundedRect(body, radius);
        ctx.DrawRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#3C3C42"), 0), new GradientStop(Color.Parse("#1E1E22"), 0.55), new GradientStop(Color.Parse("#101012"), 1) },
        }, null, tile);
        using (ctx.PushClip(tile))
        {
            ctx.DrawRectangle(new RadialGradientBrush
            {
                Center = new RelativePoint(0.72, 0.5, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.72, 0.5, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#73F36A7E"), 0), new GradientStop(Color.Parse("#00F36A7E"), 1) },
            }, null, body);
            ctx.DrawEllipse(new SolidColorBrush(Colors.White, 0.07), null, new Point(512, Inset - 4), 520, 230);
        }
        ctx.DrawRectangle(null, new Pen(new SolidColorBrush(Colors.White, 0.14), 4), new RoundedRect(body.Deflate(2), radius - 2));

        var scale = body.Width * 7.2 / 824;
        var offset = 512 - 50 * scale;
        using var __ = ctx.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset, offset));
        var step = 45.0;
        var seg = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(66, 255, 255, 255), 0), new GradientStop(Color.FromArgb(26, 255, 255, 255), 1) },
        };
        var ember = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#FFC98A"), 0), new GradientStop(Color.Parse("#F5677E"), 0.5), new GradientStop(Color.Parse("#8E5CFF"), 1) },
        };
        for (var i = 0; i < 8; i++)
        {
            var on = i == 2;
            var shift = on ? Radial.Polar(0, 0, 4, i * step) : new Point(0, 0);
            var g = Radial.Sector(50 + shift.X, 50 + shift.Y, 22, 40, i * step - step / 2 + 3.2, (i + 1) * step - step / 2 - 3.2, 2.6);
            if (on)
            {
                for (var r = 3; r >= 1; r--)
                    ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Halo.EmberRose, 0.18), r * 1.6, lineJoin: PenLineJoin.Round), g);
                ctx.DrawGeometry(ember, new Pen(new SolidColorBrush(Colors.White, 0.45), 0.35), g);
            }
            else ctx.DrawGeometry(seg, new Pen(new SolidColorBrush(Colors.White, 0.18), 0.35), g);
        }
        ctx.DrawEllipse(Brushes.White, null, new Point(50, 50), 7, 7);
    }
}
