using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using HaloConvert.Controls;
using HaloConvert.Services;

namespace HaloConvert.Views;

/// <summary>General settings: where results go, default quality and behaviour.</summary>
public sealed class SettingsPage : UserControl
{
    private readonly AppState _state;
    private readonly MainView _main;
    private readonly StackPanel _body = new() { Spacing = 14 };

    public SettingsPage(AppState state, MainView main)
    {
        _state = state;
        _main = main;
        var header = Ui.Column(4, Ui.Text("General", 26, FontWeight.Bold), Ui.Text("How HaloConvert saves and names what it makes.", 13, opacity: 0.55));
        header.Margin = new Thickness(0, 0, 0, 16);
        Content = new ScrollViewer { Content = Ui.Column(0, header, _body) };
        Build();
    }

    /// <summary>The "Save to" choices this device offers.</summary>
    public static List<(string Label, string? Folder)> SaveOptions(IPlatform platform)
    {
        var options = new List<(string Label, string? Folder)>();
        if (platform.HasSameFolder) options.Add(("Same folder", null));
        if (platform.Downloads is { } dl) options.Add(("Downloads", dl));
        if (platform.Desktop is { } desk) options.Add(("Desktop", desk));
        return options;
    }

    private void Build()
    {
        _body.Children.Clear();
        var s = _state.Settings;

        // Save to.
        var options = SaveOptions(_state.Platform);
        var chosen = s.OutputFolder ?? _state.Platform.DefaultOutput;
        var custom = chosen != null && options.All(o => !string.Equals(o.Folder, chosen, StringComparison.OrdinalIgnoreCase));
        var saveTo = Segmented(options.Select(o => o.Label).Append(OperatingSystem.IsAndroid() ? null : "Choose…").OfType<string>().ToList(),
            custom ? options.Count : options.FindIndex(o => string.Equals(o.Folder, chosen, StringComparison.OrdinalIgnoreCase)),
            async i =>
            {
                if (i < options.Count) _state.SaveSettings(x => x.OutputFolder = options[i].Folder);
                else if (await Files.PickFolderAsync(this, "Where should results go?") is { } f) _state.SaveSettings(x => x.OutputFolder = f);
                Build();
            });
        var where = Ui.Text(chosen is { } folder ? folder : "Results are saved next to each original, as name.ext. A number is added when a name is taken, so nothing is overwritten.", 12, opacity: 0.5, wrap: TextWrapping.Wrap);
        _body.Children.Add(Group("Output", Setting("Save to", saveTo), where));

        // Quality.
        int[] qualities = [100, 90, 80, 60];
        var q = Segmented(["Maximum", "High", "Balanced", "Compact"], Array.FindIndex(qualities, v => s.DefaultImageQuality >= v) is var qi && qi >= 0 ? qi : 3,
            i => { _state.SaveSettings(x => x.DefaultImageQuality = qualities[i]); Build(); return Task.CompletedTask; });
        _body.Children.Add(Group("Images", Setting("Default JPG and WEBP quality", q),
            Ui.Text("Used when you click a slice without picking from its fan-out.", 12, opacity: 0.5)));

        // Behaviour.
        var reveal = new ToggleSwitch { IsChecked = s.RevealWhenDone, OnContent = "", OffContent = "" };
        reveal.IsCheckedChanged += (_, _) => _state.SaveSettings(x => x.RevealWhenDone = reveal.IsChecked == true);
        var parallel = Segmented(["1", "2", "3", "4"], Math.Clamp(s.MaxParallelJobs, 1, 4) - 1,
            i => { _state.SaveSettings(x => x.MaxParallelJobs = i + 1); Build(); return Task.CompletedTask; });
        var rows = new List<Control>();
        if (!OperatingSystem.IsAndroid()) rows.Add(Setting(OperatingSystem.IsWindows() ? "Show in Explorer when done" : "Show the folder when done", reveal));
        rows.Add(Setting("Conversions at the same time", parallel));
        rows.Add(Ui.Text("A new number takes effect the next time HaloConvert starts.", 12, opacity: 0.5));
        _body.Children.Add(Group("Behavior", [.. rows]));

        // Privacy and about.
        var setup = Ui.Button("Run setup again", () => _main.ShowOnboarding());
        var data = Ui.Button("Open data folder", () => _state.Platform.Open(_state.Host.Data.Folder));
        var version = (System.Reflection.Assembly.GetEntryAssembly() ?? typeof(SettingsPage).Assembly).GetName().Version?.ToString(3) ?? "";
        _body.Children.Add(Group("Privacy",
            Ui.Row(10, Icons.Make(Icons.Shield, 18, new SolidColorBrush(Halo.Green)), Ui.Text($"100% offline. Files never leave this {_state.Platform.DeviceNoun}.", 13, FontWeight.SemiBold)),
            Ui.Text("HaloConvert only goes online when you ask it to download an engine. Settings and history stay in your data folder.", 12, opacity: 0.55, wrap: TextWrapping.Wrap),
            Ui.Row(8, data, setup)));
        _body.Children.Add(Group("About",
            Ui.Text($"HaloConvert {version}", 13, FontWeight.SemiBold),
            Ui.Text("Optional engines keep their own licences: FFmpeg (GPL), LibreOffice (MPL 2.0), Pandoc (GPL), Tesseract (Apache 2.0). They run as separate programs, and their source is linked on the Engines page.", 12, opacity: 0.5, wrap: TextWrapping.Wrap)));
    }

    private static Border Group(string title, params Control[] rows)
    {
        var col = new StackPanel { Spacing = 10 };
        col.Children.Add(Ui.Text(title, 15, FontWeight.Bold));
        foreach (var r in rows) col.Children.Add(r);
        return Ui.Card(col, 18);
    }

    private static Control Setting(string label, Control editor)
    {
        var row = new DockPanel();
        DockPanel.SetDock(editor, Dock.Right);
        editor.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(editor);
        row.Children.Add(Ui.Text(label, 13).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        return row;
    }

    /// <summary>A row of options where one is chosen, in the design's segmented style.</summary>
    public static Control Segmented(IReadOnlyList<string> options, int selected, Func<int, Task> choose)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            var b = new Button
            {
                Content = options[i],
                Padding = new Thickness(12, 5),
                FontSize = 12.5,
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(0),
                Classes = { i == selected ? "primary" : "ghost" },
            };
            b.Click += async (_, _) => await choose(index);
            row.Children.Add(b);
        }
        return new Border { Background = Halo.White(0.06), CornerRadius = new CornerRadius(9), Padding = new Thickness(2), Child = row };
    }
}
