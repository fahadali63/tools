using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using HaloConvert.Controls;
using HaloConvert.Services;
using Tools.Core.Storage;

namespace HaloConvert.Views;

/// <summary>Every conversion and tool run, newest first.</summary>
public sealed class HistoryPage : UserControl
{
    private readonly AppState _state;
    private readonly StackPanel _rows = new();
    private readonly TextBlock _summary = Ui.Text("", 12.5, opacity: 0.55);
    private readonly TextBox _search = new() { PlaceholderText = "Search history", Width = 220 };
    private const string Columns = "2.2*,1.6*,1.4*,1.1*,0.7*,1.1*";

    public HistoryPage(AppState state)
    {
        _state = state;
        _search.TextChanged += (_, _) => Refresh();
        var clear = Ui.Button("Clear History…", () =>
        {
            if (_confirm) { _state.ClearHistory(); _confirm = false; }
            else { _confirm = true; _clearButton!.Content = "Click again to clear"; }
        });
        _clearButton = clear;
        var tools = Ui.Row(8, _search, clear);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(tools, Dock.Right);
        tools.VerticalAlignment = VerticalAlignment.Bottom;
        head.Children.Add(tools);
        head.Children.Add(Ui.Column(4, Ui.Text("Conversion History", 26, FontWeight.Bold), _summary));

        var table = new DockPanel();
        var header = Line(Ui.Caption("File"), Ui.Caption("Route"), Ui.Caption("Result"), Ui.Caption("Engine"), Ui.Caption("Duration"), Ui.Caption("Date"));
        header.Margin = new Thickness(10, 0, 10, 8);
        DockPanel.SetDock(header, Dock.Top);
        table.Children.Add(header);
        table.Children.Add(new ScrollViewer { Content = _rows });

        var page = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        page.Children.Add(head);
        page.Children.Add(Ui.Card(table, 14));
        Content = page;
        state.HistoryChanged += Refresh;
        Refresh();
    }

    private bool _confirm;
    private readonly Button? _clearButton;

    private static Grid Line(params Control[] cells)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(OperatingSystem.IsAndroid() ? "2*,1.6*,1.4*,0,0,0" : Columns) };
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i].VerticalAlignment = VerticalAlignment.Center;
            cells[i].Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(cells[i], i);
            g.Children.Add(cells[i]);
        }
        return g;
    }

    public void Refresh()
    {
        if (_clearButton != null) { _clearButton.Content = "Clear History…"; _confirm = false; }
        _rows.Children.Clear();
        var all = _state.Host.Data.History.Load().Entries;
        var month = all.Where(e => e.Time > DateTimeOffset.Now.AddDays(-30) && e.Error is null).ToList();
        var saved = month.Where(e => e.OutputBytes > 0 && e.OutputBytes < e.InputBytes).Sum(e => e.InputBytes - e.OutputBytes);
        _summary.Text = all.Count == 0 ? "Nothing converted yet."
            : $"{AppState.Plural(month.Count, "conversion")} in the last 30 days" + (saved > 0 ? $" · {Ui.Size(saved)} saved" : "");

        var q = _search.Text?.Trim() ?? "";
        var entries = all.OrderByDescending(e => e.Time)
            .Where(e => q.Length == 0 || e.Source.Contains(q, StringComparison.OrdinalIgnoreCase) || e.PresetName.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(300).ToList();
        foreach (var e in entries) _rows.Children.Add(Row(e));
        if (entries.Count == 0)
            _rows.Children.Add(Ui.Text(all.Count == 0 ? "Converted files appear here, with what they turned into and how much space they saved." : "No matches.", 12.5, opacity: 0.45, wrap: TextWrapping.Wrap).With(t => t.Margin = new Thickness(10)));
    }

    private Control Row(HistoryEntry e)
    {
        var fromExt = Path.GetExtension(e.Source).TrimStart('.');
        var toExt = e.Output is null ? "" : Directory.Exists(e.Output) ? "folder" : Path.GetExtension(e.Output).TrimStart('.');
        var file = Ui.Row(8, Ui.Chip(fromExt.Length == 0 ? "file" : fromExt), Ui.Text(Path.GetFileName(e.Source), 12.5, FontWeight.Medium));
        var route = Ui.Row(5, Ui.Chip(fromExt.Length == 0 ? "file" : fromExt, 9.5), Icons.Make(Icons.ArrowRight, 11, Halo.White(0.4)),
            e.Error is null ? Ui.Chip(toExt.Length == 0 ? "?" : toExt, 9.5) : (Control)Ui.Text("Failed", 11.5, FontWeight.SemiBold).With(t => t.Foreground = new SolidColorBrush(Halo.Red)));
        var result = e.Error is { } err ? Ui.Text(err, 11.5, opacity: 0.55) : Ui.Text(AppState.Savings(e.InputBytes, e.OutputBytes) is var s && s != "Done" ? s.Split(" · ")[0] : e.PresetName, 12, opacity: 0.75);
        ToolTip.SetTip(result, e.Error ?? e.Output);
        var engine = Ui.Text(string.IsNullOrEmpty(e.Engine) ? e.PresetName : e.Engine, 12, opacity: 0.6);
        var duration = Ui.Mono(e.DurationMs > 0 ? (e.DurationMs < 1000 ? $"{e.DurationMs / 1000.0:0.0}s" : $"{e.DurationMs / 1000.0:0.#}s") : "", 11.5, 0.6);
        var date = Ui.Text(When(e.Time), 12, opacity: 0.6);
        var line = Line(file, route, result, engine, duration, date);
        var b = new Button { Content = line, Classes = { "row" }, Padding = new Thickness(10, 8) };
        if (e.Output is { } output) b.Click += (_, _) => _state.Platform.Reveal(output);
        return new Border { BorderBrush = Halo.White(0.06), BorderThickness = new Thickness(0, 1, 0, 0), Child = b };
    }

    public static string When(DateTimeOffset t)
    {
        var local = t.ToLocalTime();
        var now = DateTimeOffset.Now;
        if (local.Date == now.Date) return $"Today, {local:h:mm tt}";
        if (local.Date == now.Date.AddDays(-1)) return "Yesterday";
        return local.Year == now.Year ? local.ToString("MMM d") : local.ToString("MMM d, yyyy");
    }
}
