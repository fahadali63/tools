using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace HaloConvert.Controls;

/// <summary>Ring geometry, angles in degrees clockwise from 12 o'clock (the same maths as the design files).</summary>
public static class Radial
{
    public static Point Polar(double cx, double cy, double r, double deg)
    {
        var a = deg * Math.PI / 180;
        return new Point(cx + r * Math.Sin(a), cy - r * Math.Cos(a));
    }

    private static string F(Point p) => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.##} {p.Y:0.##}");
    private static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
    private static double ToDeg(double r) => r * 180 / Math.PI;

    /// <summary>SVG path data for an annular sector with optional rounded corners.</summary>
    public static string SectorPath(double cx, double cy, double r0, double r1, double a0, double a1, double corner = 0)
    {
        var span = a1 - a0;
        var c = Math.Max(0, Math.Min(corner, (r1 - r0) / 2 - 0.5));
        if (c < 0.5)
        {
            var large = span > 180 ? 1 : 0;
            return $"M{F(Polar(cx, cy, r0, a0))} L{F(Polar(cx, cy, r1, a0))} A{N(r1)} {N(r1)} 0 {large} 1 {F(Polar(cx, cy, r1, a1))} " +
                   $"L{F(Polar(cx, cy, r0, a1))} A{N(r0)} {N(r0)} 0 {large} 0 {F(Polar(cx, cy, r0, a0))} Z";
        }
        var to = ToDeg(Math.Asin(c / (r1 - c)));
        var ti = Math.Min(ToDeg(Math.Asin(c / (r0 + c))), span / 2 - 0.1);
        var dOut = Math.Sqrt((r1 - c) * (r1 - c) - c * c);
        var dIn = Math.Sqrt((r0 + c) * (r0 + c) - c * c);
        var largeO = span - 2 * to > 180 ? 1 : 0;
        var largeI = span - 2 * ti > 180 ? 1 : 0;
        return string.Join(" ",
            $"M{F(Polar(cx, cy, dIn, a0))}",
            $"L{F(Polar(cx, cy, dOut, a0))}",
            $"A{N(c)} {N(c)} 0 0 1 {F(Polar(cx, cy, r1, a0 + to))}",
            $"A{N(r1)} {N(r1)} 0 {largeO} 1 {F(Polar(cx, cy, r1, a1 - to))}",
            $"A{N(c)} {N(c)} 0 0 1 {F(Polar(cx, cy, dOut, a1))}",
            $"L{F(Polar(cx, cy, dIn, a1))}",
            $"A{N(c)} {N(c)} 0 0 1 {F(Polar(cx, cy, r0, a1 - ti))}",
            $"A{N(r0)} {N(r0)} 0 {largeI} 0 {F(Polar(cx, cy, r0, a0 + ti))}",
            $"A{N(c)} {N(c)} 0 0 1 {F(Polar(cx, cy, dIn, a0))}",
            "Z");
    }

    public static Geometry Sector(double cx, double cy, double r0, double r1, double a0, double a1, double corner = 0) =>
        Geometry.Parse(SectorPath(cx, cy, r0, r1, a0, a1, corner));

    /// <summary>The angle of a point around a centre, 0..360 clockwise from 12 o'clock.</summary>
    public static double AngleOf(Point centre, Point p)
    {
        var deg = ToDeg(Math.Atan2(p.X - centre.X, centre.Y - p.Y));
        return deg < 0 ? deg + 360 : deg;
    }

    /// <summary>Is <paramref name="angle"/> inside [a0, a1], allowing for the wrap at 360.</summary>
    public static bool Within(double angle, double a0, double a1)
    {
        double Norm(double d) => ((d % 360) + 360) % 360;
        var span = a1 - a0;
        var rel = Norm(angle - a0);
        return rel <= span;
    }
}
