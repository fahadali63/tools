using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

namespace Recast.Windows;

/// <summary>
/// The universal drop tray. It peeks from the bottom of the screen while a file is being dragged out of a folder, opens
/// when the file comes near, converts in place and sinks away when done. It never takes the focus from other windows.
/// </summary>
internal sealed class DropTray : Window
{
    public enum Phase { Hidden, Peek, Open, Busy, Done }

    private const double W = 880, H = 540, Edge = 28; // room around the panel for its glow
    private static readonly FontFamily Sans = new(new Uri("pack://application:,,,/Recast;component/"), "./Fonts/#Geist, Segoe UI");
    private static readonly FontFamily Mono = new(new Uri("pack://application:,,,/Recast;component/"), "./Fonts/#Geist Mono, Consolas");

    private readonly Grid _root = new();
    private Native.RECT _work;
    private double _scale;
    private readonly DispatcherTimer _watch = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _hide = new();
    private Theme _theme = Theme.Of("prism", "light");
    private JsonObject? _plan;
    private List<string> _files = [];
    private int _ask;
    private nint _pressedOver;
    private Native.POINT _pressedAt;
    private bool _wasDown;
    private DateTime _released;

    public Phase State { get; private set; }

    /// <summary>Asks what the files can become. The answer comes back through <see cref="ShowPlan"/>.</summary>
    public event Action<int, IReadOnlyList<string>>? Asked;
    /// <summary>Files were dropped, on a target or (null) beside one.</summary>
    public event Action<IReadOnlyList<string>, string?>? Dropped;
    public event Action? Cancelled;
    public event Action<string>? Reveal;
    public event Action? Another;

    public DropTray()
    {
        Title = "Recast drop tray";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = W;
        Height = H;
        Content = _root;
        FontFamily = Sans;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        AllowDrop = true;
        DragEnter += (_, e) => Enter(e);
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; Keep(); };
        DragLeave += (_, _) => { if (State == Phase.Open) HideIn(700); };
        Drop += (_, e) => Take(e, null);
        MouseEnter += (_, _) => _hide.Stop();
        MouseLeave += (_, _) => { if (State == Phase.Done) HideIn(2500); };
        _hide.Tick += (_, _) => { _hide.Stop(); Sink(); };
        _watch.Tick += (_, _) => Look();
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtr(hwnd, Native.GWL_EXSTYLE, Native.GetWindowLongPtr(hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        };
    }

    public void Use(string look, string mode) { _theme = Theme.Of(look, mode); if (State is Phase.Open or Phase.Peek) Draw(); }

    public bool Watching { get => _watch.IsEnabled; set { if (value) _watch.Start(); else { _watch.Stop(); if (State is Phase.Peek or Phase.Open) Sink(); } } }

    /* ---------- noticing a drag ---------- */

    // Windows shows the picture of dragged files in a window of its own, which only exists during a drag.
    private void Look()
    {
        var button = Native.GetSystemMetrics(Native.SM_SWAPBUTTON) != 0 ? Native.VK_RBUTTON : Native.VK_LBUTTON;
        var down = (Native.GetAsyncKeyState(button) & 0x8000) != 0;
        Native.GetCursorPos(out var at);
        if (down && !_wasDown) { _pressedAt = at; _pressedOver = Native.GetAncestor(Native.WindowFromPoint(at), 2); }
        if (down && State == Phase.Hidden && Dragging(at)) { Place(at); Go(Phase.Peek); }
        if (!down && _wasDown) _released = DateTime.UtcNow;
        // The drop itself arrives a moment after the button is up.
        if (!down && State is Phase.Peek or Phase.Open && !down && DateTime.UtcNow - _released > TimeSpan.FromMilliseconds(450) && !_hide.IsEnabled) Sink();
        _wasDown = down;
    }

    private bool Dragging(Native.POINT at)
    {
        if (Math.Abs(at.X - _pressedAt.X) + Math.Abs(at.Y - _pressedAt.Y) < 16) return false;
        var picture = Native.FindWindow("SysDragImage", null);
        if (picture != 0 && Native.IsWindowVisible(picture)) return true;
        return Native.ClassOf(_pressedOver) == "CabinetWClass" && Native.GetAncestor(Native.WindowFromPoint(at), 2) != _pressedOver;
    }

    private void Place(Native.POINT at)
    {
        var monitor = Native.MonitorFromPoint(at, 2);
        var info = new Native.MONITORINFO { Size = 40 };
        Native.GetMonitorInfo(monitor, ref info);
        if (Native.GetDpiForMonitor(monitor, 0, out var dpi, out _) != 0) dpi = 96;
        _scale = dpi / 96.0;
        _work = info.Work;
    }

    // While it only peeks, the window is no bigger than its pill, so files can still be dropped on everything around it.
    private void Fit(Phase phase)
    {
        if (_scale == 0) return;
        var (width, height) = phase == Phase.Peek ? (380 + 2 * Edge, 64 + 2 * Edge) : (W, H);
        int w = (int)(width * _scale), h = (int)(height * _scale), x = (_work.Left + _work.Right - w) / 2, y = _work.Bottom - h;
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        // Twice: moving to a screen with another scale makes Windows resize the window once more.
        for (var i = 0; i < 2; i++) Native.SetWindowPos(hwnd, -1, x, y, w, h, Native.SWP_NOACTIVATE);
    }

    /* ---------- files ---------- */

    private void Enter(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files || State == Phase.Busy) { e.Effects = DragDropEffects.None; e.Handled = true; return; }
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
        Keep();
        if (State == Phase.Open && files.SequenceEqual(_files)) return;
        Offer(files);
    }

    internal void Offer(IReadOnlyList<string> files)
    {
        _files = [.. files];
        _plan = null;
        Go(Phase.Open);
        Asked?.Invoke(++_ask, _files);
    }

    public void ShowPlan(JsonObject plan)
    {
        if (State != Phase.Open || (int?)plan["id"] != _ask) return;
        _plan = plan;
        Draw();
    }

    private void Take(DragEventArgs e, string? target)
    {
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
        Accept(files, target);
    }

    internal void Accept(IReadOnlyList<string> files, string? target)
    {
        _files = [.. files];
        if (target is null) Sink(); else ShowState(new JsonObject { ["state"] = "busy", ["title"] = Named(files), ["text"] = "Starting", ["p"] = 0.0, ["kind"] = (string?)_plan?["kind"] });
        Dropped?.Invoke(files, target);
    }

    /// <summary>Shows how far the dropped files are: busy, done, failed or cancelled.</summary>
    public void ShowState(JsonObject s)
    {
        switch ((string?)s["state"])
        {
            case "busy": _state = s; if (State == Phase.Busy) Update(); else Go(Phase.Busy); break;
            case "done": _state = s; Go(Phase.Done); HideIn(7000); break;
            case "failed": _state = s; Go(Phase.Done); HideIn(9000); break;
            default: Sink(); break;
        }
    }
    private JsonObject _state = [];

    private static string Named(IReadOnlyList<string> files) => System.IO.Path.GetFileName(files[0]) + (files.Count > 1 ? $" and {files.Count - 1} more" : "");

    /* ---------- showing and hiding ---------- */

    private void Keep() => _hide.Stop();
    private void HideIn(int ms) { _hide.Stop(); _hide.Interval = TimeSpan.FromMilliseconds(ms); _hide.Start(); }

    private static readonly bool Calm = !SystemParameters.ClientAreaAnimation;

    internal void Go(Phase phase)
    {
        var from = State;
        State = phase;
        _hide.Stop();
        Fit(phase);
        Draw();
        if (!IsVisible) Show();
        var panel = (FrameworkElement)_root.Children[0];
        panel.RenderTransformOrigin = new Point(0.5, 1);
        if (Calm) return;
        var move = new TranslateTransform();
        var size = new ScaleTransform();
        panel.RenderTransform = new TransformGroup { Children = { size, move } };
        var spring = new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut };
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from == Phase.Hidden ? 90 : 18, 0, TimeSpan.FromMilliseconds(420)) { EasingFunction = spring });
        var start = from == Phase.Hidden ? 0.9 : 0.96;
        size.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(start, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = spring });
        size.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(start, 1, TimeSpan.FromMilliseconds(420)) { EasingFunction = spring });
    }

    private void Sink()
    {
        if (State == Phase.Hidden) return;
        State = Phase.Hidden;
        _hide.Stop();
        if (Calm || _root.Children.Count == 0) { Hide(); return; }
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160));
        fade.Completed += (_, _) => { if (State == Phase.Hidden) Hide(); };
        var move = new TranslateTransform();
        var panel = (FrameworkElement)_root.Children[0];
        panel.RenderTransform = move;
        move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 40, TimeSpan.FromMilliseconds(160)));
        panel.BeginAnimation(OpacityProperty, fade);
    }

    /* ---------- drawing ---------- */

    internal void Draw()
    {
        _root.Children.Clear();
        _root.Children.Add(State switch { Phase.Peek => Peek(), Phase.Open => Open(), Phase.Busy => Busy(), _ => Done() });
    }

    private Border Panel(UIElement content, double radius, Thickness padding, double width, bool foil = false) => new()
    {
        Width = width, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, Edge),
        CornerRadius = new CornerRadius(radius), Padding = padding, Child = content,
        Background = new LinearGradientBrush(Theme.C(_theme.TrayTop), Theme.C(_theme.TrayBottom), 90),
        BorderThickness = new Thickness(foil ? 1.5 : 1), BorderBrush = foil ? _theme.FoilBrush(true) : Theme.B(_theme.Rim),
        Effect = new DropShadowEffect { Color = Theme.C(_theme.Glow), Opacity = _theme.Dark ? 0.45 : 0.38, BlurRadius = 30, ShadowDepth = 5, Direction = 270 },
    };

    private TextBlock Text(string text, double size, int weight = 400, string? color = null, double line = 0) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeight.FromOpenTypeWeight(weight), Foreground = Theme.B(color ?? _theme.Ink), TextTrimming = TextTrimming.CharacterEllipsis,
        LineHeight = line > 0 ? line : double.NaN, LineStackingStrategy = line > 0 ? LineStackingStrategy.BlockLineHeight : LineStackingStrategy.MaxHeight, VerticalAlignment = VerticalAlignment.Center,
    };

    private TextBlock Over(string text) { var t = Text(text, 11, 500, _theme.Ink3); t.FontFamily = Mono; t.HorizontalAlignment = HorizontalAlignment.Left; return t; }

    private static Viewbox Line(string name, double size, Brush color, double stroke = 1.75) => new()
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        Child = new Canvas { Width = 24, Height = 24, Children = { new Path { Data = Geometry.Parse(Icons.Paths.GetValueOrDefault(name) ?? Icons.Paths["action"]), Stroke = color, StrokeThickness = stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round } } },
    };

    private Border Badge(string? kind, double size) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.3), Background = _theme.Kind(kind), HorizontalAlignment = HorizontalAlignment.Left,
        Child = new Border
        {
            CornerRadius = new CornerRadius(size * 0.3), Background = new LinearGradientBrush(Color.FromArgb(82, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90),
            Child = Line(kind is not null && Icons.Paths.ContainsKey(kind) ? kind : "other", Math.Round(size * 0.4545), Brushes.White, 2),
        },
    };

    private Border Kbd(string text)
    {
        var t = Text(text, 11, 500, _theme.Ink2);
        t.FontFamily = Mono;
        return new Border { Background = Theme.B(_theme.Sunken), CornerRadius = new CornerRadius(8), Height = 22, Padding = new Thickness(8, 0, 8, 0), Child = t, VerticalAlignment = VerticalAlignment.Center };
    }

    private static Border Press(Border b, Action run) { b.Cursor = System.Windows.Input.Cursors.Hand; b.MouseLeftButtonUp += (_, e) => { e.Handled = true; run(); }; b.MouseEnter += (_, _) => b.Opacity = 0.86; b.MouseLeave += (_, _) => b.Opacity = 1; return b; }

    private Border Pill(string text, string? icon, Brush back, string ink, Brush? line = null, double height = 36)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (icon is not null) { var i = Line(icon, 15, Theme.B(ink)); i.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(i); }
        row.Children.Add(Text(text, 13, 500, ink));
        return new Border { Height = height, CornerRadius = new CornerRadius(height / 2), Padding = new Thickness(15, 0, 15, 0), Background = back, BorderBrush = line ?? Brushes.Transparent, BorderThickness = new Thickness(1), Child = row, VerticalAlignment = VerticalAlignment.Center };
    }

    private Border Peek()
    {
        var row = new DockPanel();
        var orb = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = _theme.FoilBrush(), Child = DropMark(27), Margin = new Thickness(0, 0, 12, 0) };
        DockPanel.SetDock(orb, Dock.Left);
        var key = Kbd("Ctrl Shift Space");
        key.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(key, Dock.Right);
        row.Children.Add(orb);
        row.Children.Add(key);
        row.Children.Add(Text("Drop here to recast", 15, 500));
        return Panel(row, 32, new Thickness(8.5), 380, foil: true);
    }

    private static Image DropMark(double height)
    {
        var mark = new Image { Height = height, Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Recast;component/mark.png")), HorizontalAlignment = HorizontalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
        return mark;
    }

    private DockPanel Head(string title, string text, string? kind, Action close)
    {
        var row = new DockPanel();
        var badge = Badge(kind, 64);
        badge.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(badge, Dock.Left);
        var x = Press(new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Theme.B(_theme.Sunken), Child = Line("close", 16, Theme.B(_theme.Ink2)), VerticalAlignment = VerticalAlignment.Center }, close);
        DockPanel.SetDock(x, Dock.Right);
        var chip = new Border { Height = 22, CornerRadius = new CornerRadius(11), Padding = new Thickness(8, 0, 10, 0), Margin = new Thickness(12, 0, 14, 0), Background = Theme.B(_theme.Fresh), VerticalAlignment = VerticalAlignment.Center };
        var inside = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var shield = Line("shield", 13, Theme.B(_theme.Ink), 2);
        shield.Margin = new Thickness(0, 0, 6, 0);
        inside.Children.Add(shield);
        inside.Children.Add(Text("On device", 11, 500));
        chip.Child = inside;
        DockPanel.SetDock(chip, Dock.Right);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Text(title, 18, 600, line: 24));
        _sub = Text(text, 13, 400, _theme.Ink2, 18);
        _sub.Margin = new Thickness(0, 2, 0, 0);
        words.Children.Add(_sub);
        foreach (UIElement c in new UIElement[] { badge, x, chip, words }) row.Children.Add(c);
        return row;
    }
    private TextBlock? _sub, _percent, _left;
    private Border? _bar;

    private Border Open()
    {
        var size = _files.Sum(f => { try { return File.Exists(f) ? new FileInfo(f).Length : 0; } catch (IOException) { return 0; } });
        var kinds = _files.Select(f => Directory.Exists(f) ? "Folder" : System.IO.Path.GetExtension(f).TrimStart('.').ToUpperInvariant()).Where(e => e.Length > 0).Distinct().Take(3).ToList();
        var stack = new StackPanel();
        stack.Children.Add(Head(Named(_files), string.Join(" · ", new[] { size > 0 ? Size(size) : null, string.Join(", ", kinds) }.Where(s => !string.IsNullOrEmpty(s))), (string?)_plan?["kind"] ?? Recast.Host.Planning.KindOf(_files[0]), Sink));

        var formats = _plan?["formats"] as JsonArray ?? [];
        var over = Over("DROP ON A FORMAT");
        over.Margin = new Thickness(0, 18, 0, 18);
        stack.Children.Add(over);
        var tiles = new StackPanel { Orientation = Orientation.Horizontal, Height = 140 };
        var shown = formats.Count > 6 ? 5 : formats.Count;
        for (var i = 0; i < shown; i++) tiles.Children.Add(Tile(formats[i]!.AsObject(), i > 0));
        if (formats.Count > shown)
        {
            var more = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            more.Children.Add(Line("plus", 18, Theme.B(_theme.Ink2)));
            var label = Text($"{formats.Count - shown} more", 13, 500, _theme.Ink2);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new Thickness(0, 9, 0, 0);
            more.Children.Add(label);
            tiles.Children.Add(Target(new Border { Width = 96, Margin = new Thickness(10, 0, 0, 0), CornerRadius = new CornerRadius(26), Background = Theme.B(_theme.Sunken), BorderBrush = Theme.B(_theme.Line), BorderThickness = new Thickness(1), Child = more }, null));
        }
        if (_plan is not null && formats.Count == 0) tiles.Children.Add(Text("Drop here to see what this can become.", 15, 400, _theme.Ink2));
        stack.Children.Add(tiles);

        if (_plan?["actions"] is JsonArray { Count: > 0 } actions)
        {
            var second = Over("OR DO SOMETHING");
            second.Margin = new Thickness(0, 18, 0, 18);
            stack.Children.Add(second);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 36 };
            foreach (var a in actions.Take(5))
            {
                var pill = Pill((string)a!["label"]!, (string?)a["icon"] ?? "action", Theme.B(_theme.Surface), _theme.Ink, Theme.B(_theme.Line));
                pill.Margin = new Thickness(0, 0, 8, 0);
                row.Children.Add(Target(pill, (string)a["id"]!));
            }
            stack.Children.Add(row);
        }

        var foot = new DockPanel { Margin = new Thickness(0, 18, 0, 0) };
        var esc = Kbd("Esc");
        DockPanel.SetDock(esc, Dock.Right);
        var mark = Line("shield", 15, Theme.B(_theme.Dark ? "#34d399" : "#16a864"));
        mark.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(mark, Dock.Left);
        foot.Children.Add(esc);
        foot.Children.Add(mark);
        foot.Children.Add(Text(Saves(), 13, 400, _theme.Ink2));
        stack.Children.Add(foot);
        return Panel(stack, 34, new Thickness(24, 24, 24, 20), 760);
    }

    /// <summary>Where results go, in the words of the interface.</summary>
    public Func<string> Saves { get; set; } = () => "Nothing leaves this PC.";

    // The same rounding as formatBytes in the interface.
    private static string Size(long n)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double v = n;
        var i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return (i == 0 || v >= 100 ? v.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)) + " " + units[i];
    }

    private Border Tile(JsonObject t, bool gap)
    {
        var best = (string?)t["hint"] == "Best match";
        var blocked = (string?)t["blocked"];
        var grid = new Grid();
        var badge = Badge((string?)t["category"], 44);
        badge.VerticalAlignment = VerticalAlignment.Top;
        grid.Children.Add(badge);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var label = (string)t["label"]!;
        var name = Text(label, label.Length > 5 ? 16 : 22, 500, best ? _theme.OnFoil : null, 28);
        name.FontFamily = Mono;
        words.Children.Add(name);
        var hint = Text(blocked ?? (string?)t["hint"] ?? "", 11, 400, best ? _theme.OnFoil : _theme.Ink2, 14);
        hint.Margin = new Thickness(0, 4, -8, 0);
        words.Children.Add(hint);
        grid.Children.Add(words);
        if (best)
            grid.Children.Add(new Border { Height = 20, CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 0, 8, 0), Margin = new Thickness(0, 0, -8, 0), Background = Theme.B("#140b26"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Child = Text("Best", 11, 500, "#ffffff") });
        var tile = new Border
        {
            Width = 112, Height = 140, Margin = new Thickness(gap ? 10 : 0, 0, 0, 0), Padding = new Thickness(15), CornerRadius = new CornerRadius(26), Child = grid,
            Background = best ? _theme.FoilBrush() : Theme.B(_theme.Tile), BorderBrush = Theme.B(_theme.Line), BorderThickness = new Thickness(1), Opacity = blocked is null ? 1 : 0.55,
        };
        return Target(tile, (string)t["id"]!, blocked is null, () => { name.Foreground = hint.Foreground = Brushes.White; }, () => { name.Foreground = Theme.B(best ? _theme.OnFoil : _theme.Ink); hint.Foreground = Theme.B(best ? _theme.OnFoil : _theme.Ink2); });
    }

    /// <summary>Makes a part of the tray take files, lighting up while they are over it.</summary>
    private Border Target(Border b, string? id, bool works = true, Action? on = null, Action? off = null)
    {
        var back = b.Background;
        b.AllowDrop = true;
        void Lit(bool lit)
        {
            if (!works) return;
            b.Background = lit ? Theme.B(id is null ? _theme.Surface : _theme.Brand) : back;
            if (b.Child is StackPanel { Orientation: Orientation.Horizontal } row && id is not null)
                foreach (var c in row.Children) if (c is TextBlock t) t.Foreground = lit ? Brushes.White : Theme.B(_theme.Ink); else if (c is Viewbox { Child: Canvas k }) ((Path)k.Children[0]).Stroke = lit ? Brushes.White : Theme.B(_theme.Ink);
            if (lit) on?.Invoke(); else off?.Invoke();
        }
        b.DragEnter += (_, _) => Lit(true);
        b.DragLeave += (_, _) => Lit(false);
        b.Drop += (_, e) => Take(e, works ? id : null);
        return b;
    }

    private Border Busy()
    {
        var stack = new StackPanel();
        stack.Children.Add(Head((string?)_state["title"] ?? "", (string?)_state["text"] ?? "", (string?)_state["kind"], () => { Cancelled?.Invoke(); Sink(); }));
        var row = new DockPanel { Margin = new Thickness(0, 18, 0, 0), Height = 28 };
        _percent = Text("0%", 22, 600);
        _percent.Width = 62;
        _percent.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(_percent, Dock.Right);
        row.Children.Add(_percent);
        _bar = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = _theme.FoilBrush(true), HorizontalAlignment = HorizontalAlignment.Left };
        row.Children.Add(new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = Theme.B(_theme.Sunken), Child = _bar, VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(row);
        var foot = new DockPanel { Margin = new Thickness(0, 18, 0, 0) };
        var cancel = Press(Pill("Cancel", null, Theme.B(_theme.Sunken), _theme.Ink, height: 34), () => { Cancelled?.Invoke(); Sink(); });
        DockPanel.SetDock(cancel, Dock.Right);
        foot.Children.Add(cancel);
        _left = Text("", 13, 400, _theme.Ink2);
        foot.Children.Add(_left);
        stack.Children.Add(foot);
        Update();
        return Panel(stack, 34, new Thickness(24, 24, 24, 20), 760);
    }

    private void Update()
    {
        var p = (double?)_state["p"] ?? 0;
        if (_sub is not null) _sub.Text = (string?)_state["text"] ?? "";
        if (_percent is not null) _percent.Text = $"{Math.Round(p * 100)}%";
        if (_left is not null) _left.Text = (string?)_state["note"] ?? "";
        _bar?.BeginAnimation(WidthProperty, new DoubleAnimation(Math.Max(10, p * 634), TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private Border Done()
    {
        var ok = (string?)_state["state"] == "done";
        var row = new DockPanel();
        var tick = new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = Theme.B(ok ? "#16a864" : "#e5484d"), Child = Line(ok ? "check" : "close", 26, Brushes.White, 2.5), Margin = new Thickness(0, 0, 18, 0) };
        DockPanel.SetDock(tick, Dock.Left);
        row.Children.Add(tick);
        var another = Press(Pill(ok ? "Convert another" : "Open Recast", null, Theme.B(_theme.Brand), "#ffffff"), () => { Sink(); Another?.Invoke(); });
        DockPanel.SetDock(another, Dock.Right);
        row.Children.Add(another);
        if (ok && (string?)_state["path"] is { } path)
        {
            var folder = Press(Pill("Show in Explorer", "folder", Theme.B(_theme.Surface), _theme.Ink, Theme.B(_theme.Line2)), () => { Sink(); Reveal?.Invoke(path); });
            folder.Margin = new Thickness(12, 0, 10, 0);
            DockPanel.SetDock(folder, Dock.Right);
            row.Children.Add(folder);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Text((string?)_state["title"] ?? "", 18, 600, line: 24));
        words.Children.Add(Text((string?)_state["text"] ?? "", 13, 400, ok ? _theme.Ink2 : _theme.BadText, 20));
        row.Children.Add(words);
        return Panel(row, 34, new Thickness(24), 760);
    }
}
