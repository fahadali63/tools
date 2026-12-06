using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using HaloConvert.Controls;
using HaloConvert.Services;
using Tools.Core.Engines;

namespace HaloConvert.Views;

/// <summary>First-run setup: where results go, and which engines to download.</summary>
public sealed class OnboardingView : UserControl
{
    private readonly AppState _state;
    private readonly MainView _main;
    private readonly ContentControl _step = new();
    private readonly TextBlock _counter = Ui.Text("", 11, FontWeight.SemiBold, 0.45);
    private readonly Button _back;
    private readonly Button _next;
    private readonly HashSet<string> _engines = [];
    private int _index;
    private const int Steps = 3;

    public event Action? Closed;

    public OnboardingView(AppState state, MainView main)
    {
        _state = state;
        _main = main;
        foreach (var e in state.Host.Manifest.Engines)
            if (Installable(e)) _engines.Add(e.Id);

        _back = Ui.Button("Back", () => Go(_index - 1));
        _next = Ui.Primary("Continue", () => { if (_index == Steps - 1) Finish(); else Go(_index + 1); });
        _next.Padding = new Thickness(22, 8);
        var skip = Ui.Ghost("Skip Setup", Done);

        var buttons = new DockPanel();
        DockPanel.SetDock(skip, Dock.Left);
        buttons.Children.Add(skip);
        var right = Ui.Row(8, _back, _next);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.Children.Add(right);

        var rightPane = new DockPanel { Margin = new Thickness(30, 28, 30, 22) };
        DockPanel.SetDock(buttons, Dock.Bottom);
        rightPane.Children.Add(buttons);
        rightPane.Children.Add(Ui.Column(14, _counter, _step));

        var leftPane = new Border
        {
            Width = 260,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.Parse("#40FFB86B"), 0), new GradientStop(Color.Parse("#30F5677E"), 0.5), new GradientStop(Color.Parse("#409B6BFF"), 1) },
            },
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 16,
                Children =
                {
                    new LogoMark { Size = 110, HorizontalAlignment = HorizontalAlignment.Center },
                    MainView.Wordmark(24).With(w => w.HorizontalAlignment = HorizontalAlignment.Center),
                    Ui.Text("Drop any file and a ring of formats opens under your cursor.", 12.5, opacity: 0.7, wrap: TextWrapping.Wrap)
                        .With(t => { t.TextAlignment = TextAlignment.Center; t.Width = 190; }),
                },
            },
        };

        var card = new Border
        {
            Width = 820,
            Height = 500,
            CornerRadius = new CornerRadius(18),
            ClipToBounds = true,
            Background = Halo.Glass(0.9, 0.08, 0.03),
            BorderBrush = Halo.White(0.14),
            BorderThickness = new Thickness(1),
            BoxShadow = BoxShadows.Parse("0 30 80 0 #CC000000"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new DockPanel { Children = { leftPane.With(l => DockPanel.SetDock(l, Dock.Left)), rightPane } },
        };
        if (OperatingSystem.IsAndroid()) { card.Width = double.NaN; card.Height = double.NaN; card.Margin = new Thickness(12); leftPane.IsVisible = false; }
        Content = new Panel { Background = new SolidColorBrush(Colors.Black, 0.55), Children = { card } };
        Go(0);
    }

    private bool Installable(EngineEntry e) =>
        _state.Platform.SupportsEngines && !_state.Host.Engines.IsInstalled(e.Id) &&
        e.Downloads.TryGetValue(EnginePlatform.Current, out var d) && !string.IsNullOrEmpty(d.Sha256) && EngineInstaller.CanInstall(d.Kind);

    private void Go(int index)
    {
        _index = Math.Clamp(index, 0, Steps - 1);
        _counter.Text = $"SETUP · {_index + 1} OF {Steps}";
        _back.IsVisible = _index > 0;
        _next.Content = _index == Steps - 1 ? "Start converting" : "Continue";
        _step.Content = _index switch
        {
            0 => Welcome(),
            1 => SaveTo(),
            _ => Engines(),
        };
    }

    private Control Welcome() => Ui.Column(14,
        Ui.Text("Welcome to HaloConvert", 26, FontWeight.Bold),
        Ui.Text("Two quick choices and you're ready to drag.", 13.5, opacity: 0.6),
        Point(Icons.Ring, "Drop files anywhere", "Drag files into the window and a ring of formats opens under your cursor. Let go on a slice to convert."),
        Point(Icons.Flip, "Press Tab to flip the ring", "The back of the ring has actions: resize, compress, rotate, strip EXIF, trim and more."),
        Point(Icons.Grid, $"{_state.Host.Tools.All.Count} tools", "Text, JSON, CSV, colours, QR codes, PDFs, invoices and more, all in All Tools."),
        Point(Icons.Shield, "Private by default", $"Nothing is uploaded. Files never leave this {_state.Platform.DeviceNoun}."));

    private static Control Point(string icon, string title, string text) => Ui.Row(12,
        new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(9), Background = Halo.White(0.08), Child = Icons.Make(icon, 17, new SolidColorBrush(Halo.EmberRose)).With(i => { i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; }) },
        Ui.Column(2, Ui.Text(title, 13.5, FontWeight.SemiBold), Ui.Text(text, 12, opacity: 0.55, wrap: TextWrapping.Wrap).With(t => t.MaxWidth = 430)));

    private Control SaveTo()
    {
        var options = new List<(string Label, string? Folder)> { ("Same folder", null) };
        if (_state.Platform.Downloads is { } dl) options.Add(("Downloads", dl));
        if (_state.Platform.Desktop is { } d) options.Add(("Desktop", d));
        var current = options.FindIndex(o => string.Equals(o.Folder, _state.Settings.OutputFolder, StringComparison.OrdinalIgnoreCase));
        return Ui.Column(14,
            Ui.Text("Where should results go?", 24, FontWeight.Bold),
            Ui.Text("You can change this later in General.", 13, opacity: 0.55),
            SettingsPage.Segmented(options.Select(o => o.Label).ToList(), Math.Max(0, current), i =>
            {
                _state.SaveSettings(x => x.OutputFolder = options[i].Folder);
                Go(1);
                return Task.CompletedTask;
            }),
            Ui.Text("Same folder puts photo.webp right next to photo.png. Nothing is ever overwritten.", 12, opacity: 0.45, wrap: TextWrapping.Wrap));
    }

    private Control Engines()
    {
        var list = new StackPanel { Spacing = 8 };
        long total = 0;
        foreach (var e in _state.Host.Manifest.Engines)
        {
            var installed = _state.Host.Engines.IsInstalled(e.Id);
            var can = Installable(e);
            e.Downloads.TryGetValue(EnginePlatform.Current, out var d);
            if (can && _engines.Contains(e.Id)) total += d?.SizeBytes ?? 0;
            var box = new CheckBox { IsChecked = installed || (can && _engines.Contains(e.Id)), IsEnabled = can };
            var id = e.Id;
            box.IsCheckedChanged += (_, _) => { if (box.IsChecked == true) _engines.Add(id); else _engines.Remove(id); Go(2); };
            var note = installed ? "Installed" : !can ? "Not available on this device yet" : d is { SizeBytes: > 0 } ? Ui.Size(d.SizeBytes) : "";
            list.Children.Add(Ui.Row(10, box, Ui.Column(1, Ui.Text(e.Name, 13.5, FontWeight.SemiBold), Ui.Text($"{e.Description} {note}".Trim(), 12, opacity: 0.55))));
        }
        return Ui.Column(14,
            Ui.Text("Install local engines", 24, FontWeight.Bold),
            Ui.Text(total > 0 ? $"{Ui.Size(total)}. Downloaded once, then everything works offline." : "Images, PDFs, data and archives work without them.", 13, opacity: 0.6),
            list,
            Ui.Text("They are optional. Images, PDFs, data, archives and the text tools work without them. You can add or remove them later in Conversion Engines.", 12, opacity: 0.45, wrap: TextWrapping.Wrap));
    }

    private void Finish()
    {
        var chosen = _engines.Where(id => _state.Host.Manifest.Find(id) is { } e && Installable(e)).ToList();
        Done();
        if (chosen.Count > 0)
        {
            _main.Navigate("engines");
            _main.Engines.InstallMissing(chosen);
        }
    }

    private void Done()
    {
        _state.SaveSettings(s => s.OnboardingDone = true);
        Closed?.Invoke();
    }
}
