using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using HaloConvert.Controls;
using HaloConvert.Services;
using Tools.Core.Engines;

namespace HaloConvert.Views;

/// <summary>The optional local engines: what is installed, and Install / Update / Remove buttons.</summary>
public sealed class EnginesPage : UserControl
{
    private readonly AppState _state;
    private readonly StackPanel _rows = new() { Spacing = 0 };
    private readonly TextBlock _disk = Ui.Text("", 12, opacity: 0.5);
    private readonly Dictionary<string, (double Progress, string? Error)> _busy = [];
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };

    public EnginesPage(AppState state)
    {
        _state = state;
        var header = Ui.Column(4, Ui.Text("Conversion Engines", 26, FontWeight.Bold),
            Ui.Text("Optional command-line tools that add audio, video, office documents and text recognition. They are downloaded once, checked against a fingerprint, and then everything works offline.", 13, opacity: 0.55, wrap: TextWrapping.Wrap));
        header.Margin = new Thickness(0, 0, 0, 16);

        var titleRow = new DockPanel();
        DockPanel.SetDock(_disk, Dock.Right);
        _disk.VerticalAlignment = VerticalAlignment.Center;
        titleRow.Children.Add(_disk);
        titleRow.Children.Add(Ui.Column(2, Ui.Text("Local Engines", 15, FontWeight.Bold),
            Ui.Text("Every conversion runs on this device. Built-in engines need nothing extra.", 12, opacity: 0.5)));

        var builtIn = Ui.Card(Ui.Column(6,
            Ui.Text("Built in", 15, FontWeight.Bold),
            Ui.Text("Images (Skia), PDF pages and text (PDFium, PdfPig), Markdown, JSON, YAML, CSV, Excel, ZIP and TAR, QR codes, and all the text and data tools.", 12.5, opacity: 0.6, wrap: TextWrapping.Wrap),
            Ui.Status("Ready", Halo.Green)), 18);
        builtIn.Margin = new Thickness(0, 14, 0, 0);

        var list = Ui.Card(Ui.Column(12, titleRow, _rows), 18);
        Content = new ScrollViewer { Content = Ui.Column(0, header, list, builtIn) };
        Refresh();
    }

    public void Refresh()
    {
        _rows.Children.Clear();
        long disk = 0;
        foreach (var engine in _state.Host.Manifest.Engines)
        {
            var folder = _state.Host.Engines.LocationOf(engine.Id);
            if (folder != null && Directory.Exists(folder)) disk += AppState.SizeOf(folder);
            _rows.Children.Add(Row(engine));
        }
        _disk.Text = disk > 0 ? $"{Ui.Size(disk)} on disk" : "Nothing installed yet";
    }

    private Control Row(EngineEntry engine)
    {
        var store = _state.Host.Engines;
        var installed = store.IsInstalled(engine.Id);
        var version = store.InstalledVersion(engine.Id);
        engine.Downloads.TryGetValue(EnginePlatform.Current, out var download);
        var canInstall = _state.Platform.SupportsEngines && download != null && !string.IsNullOrEmpty(download.Sha256) && EngineInstaller.CanInstall(download.Kind);
        var update = installed && version != engine.Version && canInstall;
        _busy.TryGetValue(engine.Id, out var busy);
        var working = _busy.ContainsKey(engine.Id) && busy.Error is null;

        var name = Ui.Row(8, Ui.Text(engine.Name, 14, FontWeight.SemiBold));
        var shown = installed ? version : engine.Version;
        if (!string.IsNullOrEmpty(shown) && shown != "PIN") name.Children.Add(Pill($"v{shown}"));
        if (update) name.Children.Add(Ui.Text($"→ {engine.Version} available", 11.5, FontWeight.SemiBold, 0.9).With(t => t.Foreground = new SolidColorBrush(Halo.Petal)));
        var info = Ui.Column(3, name, Ui.Text(engine.Description, 12.5, opacity: 0.6, wrap: TextWrapping.Wrap),
            Ui.Text(Meta(engine, download), 11, opacity: 0.38, wrap: TextWrapping.Wrap));
        if (working)
            info.Children.Add(new ProgressBar { Minimum = 0, Maximum = 1, Value = busy.Progress, Margin = new Thickness(0, 6, 0, 0), IsIndeterminate = busy.Progress >= 0.9 });
        if (busy.Error is { } error)
            info.Children.Add(Ui.Text(error, 12, opacity: 1, wrap: TextWrapping.Wrap).With(t => t.Foreground = new SolidColorBrush(Color.Parse("#FF8A80"))));

        Control status = installed ? Ui.Status("Ready", Halo.Green)
            : working ? Ui.Text(busy.Progress >= 0.9 ? "Installing…" : $"Downloading {busy.Progress / 0.9:P0}", 12, FontWeight.SemiBold, 0.7)
            : canInstall ? Ui.Status("Not installed", Avalonia.Media.Colors.Gray)
            : Ui.Status(!_state.Platform.SupportsEngines ? "Not on this device" : "Not available yet", Avalonia.Media.Colors.Gray);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        if (!working)
        {
            if (update) actions.Children.Add(Ui.Primary("Update", () => Install(engine)));
            else if (!installed && canInstall) actions.Children.Add(Ui.Primary("Install", () => Install(engine)));
            if (installed) actions.Children.Add(Ui.Button("Remove", () => Remove(engine)));
        }

        var right = Ui.Row(16, status, actions);
        var row = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(right, Dock.Right);
        right.Margin = new Thickness(16, 0, 0, 0);
        row.Children.Add(right);
        row.Children.Add(info);
        return new Border { BorderBrush = Halo.White(0.08), BorderThickness = new Thickness(0, 1, 0, 0), Child = row, Padding = new Thickness(0, 0, 0, 12) };
    }

    private static string Meta(EngineEntry engine, EngineDownload? d)
    {
        var parts = new List<string>();
        if (d is { SizeBytes: > 0 }) parts.Add($"{Ui.Size(d.SizeBytes)} download");
        if (d is { Kind: "msi" or "exe" }) parts.Add("runs its own installer");
        if (!string.IsNullOrEmpty(engine.License)) parts.Add(engine.License);
        return string.Join(" · ", parts);
    }

    private static Border Pill(string text) => new()
    {
        Background = Halo.White(0.08),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(6, 1),
        VerticalAlignment = VerticalAlignment.Center,
        Child = Ui.Mono(text, 11, 0.75),
    };

    public async void Install(EngineEntry engine)
    {
        _busy[engine.Id] = (0, null);
        Refresh();
        var progress = new Progress<double>(p => { _busy[engine.Id] = (p, null); Refresh(); });
        try
        {
            await _state.Host.CreateInstaller(Http).InstallAsync(engine, EnginePlatform.Current, progress);
            _busy.Remove(engine.Id);
            _state.ReloadEngines();
            _state.NotifyEngine($"{engine.Name} is ready");
        }
        catch (Exception e)
        {
            _busy[engine.Id] = (0, e is EngineInstallException ? e.Message : $"The download didn't finish: {e.Message}");
        }
        Refresh();
    }

    /// <summary>Installs every engine that is missing and can be installed here.</summary>
    public void InstallMissing(IEnumerable<string>? ids = null)
    {
        foreach (var engine in _state.Host.Manifest.Engines)
        {
            if (ids != null && !ids.Contains(engine.Id)) continue;
            if (_state.Host.Engines.IsInstalled(engine.Id) || _busy.ContainsKey(engine.Id)) continue;
            if (!engine.Downloads.TryGetValue(EnginePlatform.Current, out var d) || string.IsNullOrEmpty(d.Sha256) || !EngineInstaller.CanInstall(d.Kind)) continue;
            Install(engine);
        }
    }

    private async void Remove(EngineEntry engine)
    {
        try
        {
            await _state.Host.CreateInstaller(Http).UninstallAsync(engine.Id);
        }
        catch (Exception e)
        {
            _busy[engine.Id] = (0, $"Couldn't remove it: {e.Message}");
        }
        _state.ReloadEngines();
        Refresh();
    }
}

public static class ControlExtensions
{
    public static T With<T>(this T control, Action<T> change)
    {
        change(control);
        return control;
    }
}
