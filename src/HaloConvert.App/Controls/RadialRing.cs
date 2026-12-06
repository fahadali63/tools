using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace HaloConvert.Controls;

/// <summary>One choice on a ring sub-arc, e.g. "Balanced" "Q 75".</summary>
public sealed record RingPreset(string Label, string? Detail = null);

/// <summary>One slice of the ring.</summary>
public sealed record RingSlice(string Id, string Label, string Icon, IReadOnlyList<RingPreset>? Presets = null, int DefaultPreset = 0, bool Dim = false, string? Hint = null);

/// <summary>
/// The glass donut of formats or actions. Hovering a slice lifts it and fans out its presets; clicking a slice or a
/// preset raises <see cref="Invoked"/>. Drag-and-drop hosts call <see cref="Track"/> with the drag position instead.
/// </summary>
public sealed class RadialRing : Control
{
    private IReadOnlyList<RingSlice> _slices = [];
    private int? _active;
    private int _preset;
    private double _appear = 1;
    private DispatcherTimer? _timer;
    private DateTime _appearStart;

    public double R0 { get; set; } = 78;
    public double R1 { get; set; } = 168;
    public double Corner { get; set; } = 14;
    public double Pad { get; set; } = 1.6;
    public double Lift { get; set; } = 10;
    public double SubGap { get; set; } = 10;
    public double SubWidth { get; set; } = 62;
    public double PresetSpan { get; set; } = 30;
    public double IconSize { get; set; } = 22;
    public double LabelSize { get; set; } = 12.5;

    public string CenterTitle { get; set; } = "";
    public string CenterSubtitle { get; set; } = "";
    public string CenterHint { get; set; } = "";

    /// <summary>Raised with the slice and the chosen preset (or its default).</summary>
    public event Action<int, int>? Invoked;

    /// <summary>Raised when the highlighted slice changes (null when the pointer leaves).</summary>
    public event Action<int?>? ActiveChanged;

    public IReadOnlyList<RingSlice> Slices
    {
        get => _slices;
        set
        {
            _slices = value;
            _active = null;
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public int? Active => _active;
    public int ActivePreset => _preset;

    private double Outer => R1 + Lift + SubGap + SubWidth;
    private double Side => Math.Ceiling(Outer * 2 + 48);
    private double Step => 360.0 / Math.Max(1, _slices.Count);
    private Point Centre => new(Bounds.Width / 2, Bounds.Height / 2);

    public RadialRing()
    {
        Effect = new DropShadowEffect { BlurRadius = 36, OffsetX = 0, OffsetY = 14, Color = Colors.Black, Opacity = 0.55 };
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Side, Side);

    /// <summary>Plays the bloom: the ring grows in and turns into place.</summary>
    public void Bloom()
    {
        _appear = 0;
        _appearStart = DateTime.UtcNow;
        _timer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Render, (_, _) =>
        {
            var t = Math.Min(1, (DateTime.UtcNow - _appearStart).TotalMilliseconds / 320);
            _appear = t;
            InvalidateVisual();
            if (t >= 1) _timer!.Stop();
        });
        _timer.Start();
    }

    private (double A0, double A1) Angles(int i) => (i * Step - Step / 2 + Pad, (i + 1) * Step - Step / 2 - Pad);

    /// <summary>Which slice (and preset, when over the fan-out) is under a point in this control's coordinates.</summary>
    public (int? Slice, int? Preset) HitTest(Point p)
    {
        if (_slices.Count == 0) return (null, null);
        var c = Centre;
        var dist = Math.Sqrt((p.X - c.X) * (p.X - c.X) + (p.Y - c.Y) * (p.Y - c.Y));
        var angle = Radial.AngleOf(c, p);
        var s0 = R1 + Lift + SubGap;
        if (_active is { } a && _slices[a].Presets is { Count: > 0 } presets && dist >= s0 - 4 && dist <= s0 + SubWidth + 6)
        {
            for (var j = 0; j < presets.Count; j++)
            {
                var (p0, p1) = PresetAngles(a, j, presets.Count);
                if (Radial.Within(angle, p0 - 0.9, p1 + 0.9)) return (a, j);
            }
        }
        if (dist < R0 - 2 || dist > R1 + Lift + 4) return (null, null);
        var index = (int)Math.Floor(((angle + Step / 2) % 360) / Step) % _slices.Count;
        return (index, null);
    }

    private (double, double) PresetAngles(int slice, int j, int count)
    {
        var mid = slice * Step;
        var start = mid - count * PresetSpan / 2;
        return (start + j * PresetSpan + 0.9, start + (j + 1) * PresetSpan - 0.9);
    }

    /// <summary>Moves the highlight to the slice under <paramref name="p"/>. Returns what is under it.</summary>
    public (int? Slice, int? Preset) Track(Point p)
    {
        var (slice, preset) = HitTest(p);
        if (slice is { } s && _slices[s].Dim) slice = null;
        if (slice != _active && preset is null)
        {
            // Leaving the active slice for the fan-out must not close the fan-out.
            _active = slice;
            _preset = slice is { } x ? _slices[x].DefaultPreset : 0;
            ActiveChanged?.Invoke(_active);
        }
        if (preset is { } pr) _preset = pr;
        InvalidateVisual();
        return (_active, preset);
    }

    public void Clear()
    {
        if (_active is null) return;
        _active = null;
        ActiveChanged?.Invoke(null);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Track(e.GetPosition(this));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        Clear();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var (slice, preset) = Track(e.GetPosition(this));
        if (slice is { } s && !_slices[s].Dim)
            Invoked?.Invoke(s, preset ?? _preset);
        e.Handled = true;
    }

    private static readonly Typeface Bold = new(Halo.Font, FontStyle.Normal, FontWeight.Bold);
    private static readonly Typeface Semi = new(Halo.Font, FontStyle.Normal, FontWeight.SemiBold);
    private static readonly Typeface Regular = new(Halo.Font, FontStyle.Normal, FontWeight.Normal);

    private static FormattedText Label(string text, Typeface face, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, brush);

    private static void DrawCentered(DrawingContext ctx, FormattedText t, Point at) =>
        ctx.DrawText(t, new Point(at.X - t.Width / 2, at.Y - t.Height / 2));

    public override void Render(DrawingContext ctx)
    {
        if (_slices.Count == 0) return;
        var c = Centre;
        var ease = 1 - Math.Pow(1 - _appear, 3);
        var scale = 0.55 + 0.45 * ease;
        var rotate = -14 * (1 - ease) * Math.PI / 180;
        var m = Matrix.CreateTranslation(-c.X, -c.Y) * Matrix.CreateRotation(rotate) * Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(c.X, c.Y);
        using var _t = ctx.PushTransform(m);
        using var _o = ctx.PushOpacity(ease);

        var glass = Halo.Glass();
        var rest = new SolidColorBrush(Colors.White, 0.05);
        var restPen = new Pen(new SolidColorBrush(Colors.White, 0.14), 1);
        var onPen = new Pen(new SolidColorBrush(Colors.White, 0.4), 1);
        var ember = Halo.Ember();
        var lr = (R0 + R1) / 2;

        for (var i = 0; i < _slices.Count; i++)
        {
            var s = _slices[i];
            var on = i == _active && !s.Dim;
            var (a0, a1) = Angles(i);
            var g = Radial.Sector(c.X, c.Y, R0, R1 + (on ? Lift : 0), a0, a1, Corner);
            using (ctx.PushOpacity(s.Dim ? 0.3 : 1))
            {
                if (on)
                {
                    // A soft ember glow around the lifted slice.
                    for (var k = 3; k >= 1; k--)
                        ctx.DrawGeometry(null, new Pen(new SolidColorBrush(Halo.EmberRose, 0.10), k * 7, lineJoin: PenLineJoin.Round), g);
                    ctx.DrawGeometry(ember, onPen, g);
                }
                else
                {
                    ctx.DrawGeometry(glass, null, g);
                    ctx.DrawGeometry(rest, restPen, g);
                }
            }
        }

        // Fan-out of presets beside the active slice.
        if (_active is { } act && _slices[act].Presets is { Count: > 0 } presets && !_slices[act].Dim)
        {
            var s0 = R1 + Lift + SubGap;
            for (var j = 0; j < presets.Count; j++)
            {
                var (p0, p1) = PresetAngles(act, j, presets.Count);
                var g = Radial.Sector(c.X, c.Y, s0, s0 + SubWidth, p0, p1, Math.Min(Corner, 10));
                var sel = j == _preset;
                ctx.DrawGeometry(glass, null, g);
                ctx.DrawGeometry(sel ? ember : new SolidColorBrush(Halo.EmberRose, 0.14), sel ? onPen : restPen, g);
                var pos = Radial.Polar(c.X, c.Y, s0 + SubWidth / 2, (p0 + p1) / 2);
                var title = Label(presets[j].Label, Semi, 11.5, Halo.White(sel ? 1 : 0.9));
                if (presets[j].Detail is { } detail)
                {
                    var d = Label(detail, Regular, 10, Halo.White(sel ? 0.8 : 0.5));
                    DrawCentered(ctx, title, new Point(pos.X, pos.Y - d.Height / 2));
                    DrawCentered(ctx, d, new Point(pos.X, pos.Y + title.Height / 2));
                }
                else DrawCentered(ctx, title, pos);
            }
        }

        // Icons and labels.
        for (var i = 0; i < _slices.Count; i++)
        {
            var s = _slices[i];
            var on = i == _active;
            var (a0, a1) = Angles(i);
            var pos = Radial.Polar(c.X, c.Y, lr + (on ? Lift / 2 : 0), (a0 + a1) / 2);
            using (ctx.PushOpacity(s.Dim ? 0.3 : 1))
            {
                var text = Label(s.Label, Bold, LabelSize, Halo.White(1));
                var iconTop = pos.Y - (IconSize + 4 + text.Height) / 2;
                var k = IconSize / 24;
                using (ctx.PushTransform(Matrix.CreateScale(k, k) * Matrix.CreateTranslation(pos.X - IconSize / 2, iconTop)))
                    ctx.DrawGeometry(null, new Pen(Halo.White(on ? 1 : 0.85), 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Geometry.Parse(s.Icon));
                ctx.DrawText(text, new Point(pos.X - text.Width / 2, iconTop + IconSize + 4));
            }
        }

        // Hollow centre.
        var cr = R0 - 8;
        var circle = new EllipseGeometry(new Rect(c.X - cr, c.Y - cr, cr * 2, cr * 2));
        ctx.DrawGeometry(glass, new Pen(new SolidColorBrush(Colors.White, 0.18), 1), circle);
        var lines = new List<FormattedText>();
        if (CenterTitle.Length > 0) lines.Add(Label(CenterTitle, Bold, 14, Brushes.White));
        if (CenterSubtitle.Length > 0) lines.Add(Label(CenterSubtitle, Regular, 11.5, Halo.White(0.6)));
        if (CenterHint.Length > 0) lines.Add(Label(CenterHint, Semi, 10.5, new SolidColorBrush(Halo.Petal)));
        foreach (var t in lines) t.MaxTextWidth = cr * 1.7;
        var total = lines.Sum(t => t.Height) + Math.Max(0, lines.Count - 1) * 3;
        var y = c.Y - total / 2;
        foreach (var t in lines)
        {
            ctx.DrawText(t, new Point(c.X - t.Width / 2, y));
            y += t.Height + 3;
        }
    }
}
