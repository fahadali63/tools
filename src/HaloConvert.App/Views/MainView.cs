using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using HaloConvert.Controls;
using HaloConvert.Services;

namespace HaloConvert.Views;

/// <summary>The window's content: sidebar, the current page, the toast and the first-run setup.</summary>
public sealed class MainView : UserControl
{
    private readonly AppState _state;
    private readonly ContentControl _page = new();
    private readonly Dictionary<string, Button> _nav = [];
    private readonly Panel _overlay = new();
    private readonly Border _toast;
    private readonly DispatcherTimer _toastTimer;
    private readonly TextBlock _queueBadge = Ui.Text("", 11, FontWeight.SemiBold, 0.5);

    public ConvertPage Convert { get; }
    public ToolsPage Tools { get; }
    public EnginesPage Engines { get; }
    public HistoryPage History { get; }
    public SettingsPage Settings { get; }
    public string Current { get; private set; } = "convert";

    public MainView(AppState state)
    {
        _state = state;
        Convert = new ConvertPage(state, this);
        Tools = new ToolsPage(state, this);
        Engines = new EnginesPage(state);
        History = new HistoryPage(state);
        Settings = new SettingsPage(state, this);

        var compact = OperatingSystem.IsAndroid();
        var root = new Grid { ColumnDefinitions = compact ? new ColumnDefinitions("*") : new ColumnDefinitions("236,*"), RowDefinitions = compact ? new RowDefinitions("*,Auto") : new RowDefinitions("*") };
        root.Children.Add(new Ambient());
        Grid.SetColumnSpan(root.Children[0], compact ? 1 : 2);
        Grid.SetRowSpan(root.Children[0], compact ? 2 : 1);

        var sidebar = compact ? BuildTabBar() : BuildSidebar();
        if (compact) Grid.SetRow(sidebar, 1);
        root.Children.Add(sidebar);
        if (!compact) Grid.SetColumn(_page, 1);
        _page.Margin = compact ? new Thickness(14, 18, 14, 0) : new Thickness(30, 26, 30, 24);
        root.Children.Add(_page);

        _toast = BuildToast();
        _toastTimer = new DispatcherTimer(TimeSpan.FromSeconds(7), DispatcherPriority.Normal, (_, _) => HideToast());
        _overlay.Children.Add(_toast);
        Grid.SetColumnSpan(_overlay, compact ? 1 : 2);
        root.Children.Add(_overlay);
        _overlay.IsHitTestVisible = true;
        _overlay.Background = null;

        Content = root;
        Navigate("convert");

        state.Finished += ShowToast;
        state.QueueChanged += () =>
        {
            var active = state.Queue.Count(q => q.State is WorkState.Running or WorkState.Waiting);
            _queueBadge.Text = active > 0 ? active.ToString() : "";
        };

        // Dropping files anywhere opens the ring under the cursor.
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragEnterEvent, OnDrag);
        AddHandler(DragDrop.DragOverEvent, OnDrag);
        AddHandler(DragDrop.DragLeaveEvent, (_, e) => Convert.DragLeft());
        AddHandler(DragDrop.DropEvent, OnDrop);

        if (!state.Settings.OnboardingDone) ShowOnboarding();
    }

    private void OnDrag(object? sender, DragEventArgs e)
    {
        if (Files.InDrag(e).Count == 0) { e.DragEffects = DragDropEffects.None; return; }
        if (Current != "convert" && Current != "tools") Navigate("convert");
        e.DragEffects = DragDropEffects.Copy;
        if (Current == "convert") Convert.DragOver(e);
        else Tools.DragOver(e);
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var paths = await Files.ToPathsAsync(Files.InDrag(e));
        if (paths.Count == 0) return;
        if (Current == "tools") Tools.AddFiles(paths);
        else Convert.Dropped(paths, e);
    }

    /// <summary>Opens the ring for files passed in from outside (command line, Open with).</summary>
    public void Load(IReadOnlyList<string> files)
    {
        Navigate("convert");
        // Explorer starts the app once per selected file; ones that arrive together join the same ring.
        var merge = Convert.HasFiles && DateTime.UtcNow - _lastLoad < TimeSpan.FromSeconds(3);
        _lastLoad = DateTime.UtcNow;
        Convert.SetFiles(merge ? [.. Convert.CurrentFiles, .. files] : files);
    }

    private DateTime _lastLoad;

    public void Navigate(string page)
    {
        Current = page;
        _page.Content = page switch
        {
            "tools" => Tools,
            "engines" => Engines,
            "history" => History,
            "settings" => Settings,
            _ => Convert,
        };
        foreach (var (id, b) in _nav) b.Classes.Set("selected", id == page);
        if (page == "engines") Engines.Refresh();
        if (page == "history") History.Refresh();
    }

    public void OpenTool(string toolId, IReadOnlyList<string>? files = null, string? text = null, string? output = null)
    {
        Navigate("tools");
        Tools.Select(toolId, files, text, output);
    }

    private static readonly (string Id, string Label, string Icon)[] Pages =
    [
        ("convert", "Convert", Icons.Ring),
        ("tools", "All Tools", Icons.Grid),
        ("engines", "Conversion Engines", Icons.Cpu),
        ("history", "History", Icons.Clock),
        ("settings", "General", Icons.Sliders),
    ];

    private Control BuildSidebar()
    {
        var nav = new StackPanel { Spacing = 2, Margin = new Thickness(0, 18, 0, 0) };
        foreach (var (id, label, icon) in Pages)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var ic = Icons.Make(icon, 16, new SolidColorBrush(Halo.EmberRose));
            row.Children.Add(ic);
            var text = Ui.Text(label, 13, FontWeight.Medium);
            text.Margin = new Thickness(10, 0, 0, 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            if (id == "convert")
            {
                Grid.SetColumn(_queueBadge, 2);
                _queueBadge.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(_queueBadge);
            }
            var b = new Button { Content = row, Classes = { "nav" } };
            b.Click += (_, _) => Navigate(id);
            _nav[id] = b;
            nav.Children.Add(b);
            b.Classes.CollectionChanged += (_, _) => ((Avalonia.Controls.Shapes.Path)((Canvas)((Viewbox)ic).Child!).Children[0]).Stroke =
                b.Classes.Contains("selected") ? Brushes.White : new SolidColorBrush(Halo.EmberRose);
        }

        var brand = Ui.Row(10, new LogoMark { Size = 34 }, Wordmark(19));
        var offline = Ui.Card(Ui.Row(10,
            Icons.Make(Icons.Shield, 18, new SolidColorBrush(Halo.Green)),
            Ui.Column(1, Ui.Text("100% Offline", 12, FontWeight.SemiBold), Ui.Text($"Files never leave this {_state.Platform.DeviceNoun}", 11, opacity: 0.45))), 10, 10);
        offline.VerticalAlignment = VerticalAlignment.Bottom;

        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(offline, Dock.Bottom);
        dock.Children.Add(offline);
        var top = Ui.Column(0, brand, nav);
        dock.Children.Add(top);

        return new Border
        {
            Background = Halo.Glass(),
            BorderBrush = new SolidColorBrush(Colors.Black, 0.4),
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(12, 20, 12, 14),
            Child = dock,
        };
    }

    private Control BuildTabBar()
    {
        var grid = new Avalonia.Controls.Primitives.UniformGrid { Rows = 1 };
        foreach (var (id, label, icon) in Pages)
        {
            var b = new Button
            {
                Classes = { "nav" },
                Height = 58,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Content = new StackPanel { Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center, Children = { Icons.Make(icon, 18), Ui.Text(label.Split(' ')[0] == "Conversion" ? "Engines" : label.Split(' ')[^1], 10.5, FontWeight.Medium) } },
            };
            b.Click += (_, _) => Navigate(id);
            _nav[id] = b;
            grid.Children.Add(b);
        }
        return new Border { Background = Halo.Pane(), Padding = new Thickness(6, 4, 6, 10), Child = grid };
    }

    public static Control Wordmark(double size) => new TextBlock
    {
        FontSize = size,
        VerticalAlignment = VerticalAlignment.Center,
        Inlines = new Avalonia.Controls.Documents.InlineCollection
        {
            new Avalonia.Controls.Documents.Run("Halo") { FontWeight = FontWeight.Bold, Foreground = Brushes.White },
            new Avalonia.Controls.Documents.Run("Convert") { FontWeight = FontWeight.Medium, Foreground = Halo.White(0.62) },
        },
    };

    // ---------- Toast ----------

    private readonly TextBlock _toastTitle = Ui.Text("", 13, FontWeight.SemiBold);
    private readonly TextBlock _toastDetail = Ui.Text("", 12, opacity: 0.6);
    private readonly Button _toastShow = Ui.Ghost("Show in folder");
    private IReadOnlyList<string> _toastFiles = [];

    private Border BuildToast()
    {
        _toastShow.Foreground = new SolidColorBrush(Halo.Petal);
        _toastShow.Padding = new Thickness(0, 4, 0, 0);
        _toastShow.Click += (_, _) => { if (_toastFiles.Count > 0) _state.Platform.Reveal(_toastFiles[0]); HideToast(); };
        var close = new Button { Content = Icons.Make(Icons.X, 12), Classes = { "ghost" }, Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Top };
        close.Click += (_, _) => HideToast();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        head.Children.Add(Ui.Row(7, new LogoMark { Size = 18 }, Ui.Text("HALOCONVERT", 10.5, FontWeight.SemiBold, 0.5)));
        var now = Ui.Text("now", 11, opacity: 0.4);
        Grid.SetColumn(now, 2);
        head.Children.Add(now);
        var body = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        body.Children.Add(close);
        body.Children.Add(Ui.Column(3, head, _toastTitle, _toastDetail, _toastShow));
        return new Border
        {
            Width = 340,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = OperatingSystem.IsAndroid() ? VerticalAlignment.Top : VerticalAlignment.Bottom,
            Margin = new Thickness(0, 16, 22, 22),
            Padding = new Thickness(14, 12, 10, 10),
            CornerRadius = new CornerRadius(16),
            Background = Halo.Glass(0.82, 0.12, 0.05),
            BorderBrush = new SolidColorBrush(Colors.White, 0.16),
            BorderThickness = new Thickness(1),
            BoxShadow = BoxShadows.Parse("0 18 40 0 #99000000"),
            Child = body,
            IsVisible = false,
            Opacity = 0,
            Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) }],
        };
    }

    public void ShowToast(Completed done)
    {
        _toastTitle.Text = done.Title;
        _toastTitle.Foreground = done.Failed ? new SolidColorBrush(Color.Parse("#FF8A80")) : Brushes.White;
        _toastDetail.Text = done.Detail;
        _toastFiles = done.Outputs;
        _toastShow.IsVisible = done.Outputs.Count > 0;
        _toastShow.Content = OperatingSystem.IsWindows() ? "Show in Explorer" : OperatingSystem.IsAndroid() ? "Save a copy…" : "Show in folder";
        _toast.IsVisible = true;
        _toast.Opacity = 1;
        _toastTimer.Stop();
        _toastTimer.Start();
        if (!done.Failed && done.Outputs.Count > 0 && _state.Settings.RevealWhenDone && !OperatingSystem.IsAndroid())
            _state.Platform.Reveal(done.Outputs[0]);
    }

    private void HideToast()
    {
        _toastTimer.Stop();
        _toast.Opacity = 0;
        DispatcherTimer.RunOnce(() => { if (_toast.Opacity == 0) _toast.IsVisible = false; }, TimeSpan.FromMilliseconds(240));
    }

    // ---------- First run ----------

    public void ShowOnboarding()
    {
        var setup = new OnboardingView(_state, this);
        setup.Closed += () => _overlay.Children.Remove(setup);
        _overlay.Children.Add(setup);
    }
}
