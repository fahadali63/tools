using Avalonia.Input.Platform;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using HaloConvert.Controls;
using HaloConvert.Services;
using Tools.Core.Toolkit;

namespace HaloConvert.Views;

/// <summary>Every tool in the catalogue, with a panel built from its parameters.</summary>
public sealed class ToolsPage : UserControl
{
    private readonly AppState _state;
    private readonly MainView _main;
    private readonly TextBox _search = new() { PlaceholderText = "Search tools", Classes = { "search" } };
    private readonly ComboBox _category = new();
    private readonly ListBox _list = new() { Background = Brushes.Transparent };
    private readonly ContentControl _panel = new();
    private readonly TextBlock _count = Ui.Text("", 11.5, opacity: 0.45);
    private ITool? _tool;

    // Panel state for the selected tool.
    private readonly List<string> _files = [];
    private TextBox? _input;
    private StackPanel? _fileList;
    private readonly Dictionary<string, Func<string>> _values = [];
    private readonly TextBox _output = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Classes = { "code" }, MinHeight = 120, MaxHeight = 420 };
    private readonly StackPanel _outputFiles = new() { Spacing = 4 };
    private readonly TextBlock _error = new() { Foreground = new SolidColorBrush(Color.Parse("#FF8A80")), FontSize = 12.5, TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _live;
    private Button? _run;
    private CancellationTokenSource? _running;

    public ToolsPage(AppState state, MainView main)
    {
        _state = state;
        _main = main;
        var categories = new List<string> { "All categories" };
        categories.AddRange(state.Host.Tools.All.Select(t => t.Category).Distinct().OrderBy(c => c));
        _category.ItemsSource = categories;
        _category.SelectedIndex = 0;
        _category.HorizontalAlignment = HorizontalAlignment.Stretch;
        _category.SelectionChanged += (_, _) => Filter();
        _search.TextChanged += (_, _) => Filter();
        _search.InnerLeftContent = new Border { Padding = new Thickness(8, 0, 0, 0), Child = Icons.Make(Icons.Search, 14, Halo.White(0.45)) };

        _list.ItemTemplate = new FuncDataTemplate<ITool>((t, _) => t is null ? new TextBlock() : new StackPanel
        {
            Spacing = 1,
            Margin = new Thickness(2, 1),
            Children = { Ui.Text(t.Name, 13, FontWeight.Medium), Ui.Text(t.Category, 11, opacity: 0.42) },
        });
        _list.SelectionChanged += (_, _) => { if (_list.SelectedItem is ITool t && t != _tool) Show(t); };

        var left = new DockPanel { Margin = new Thickness(0, 0, 16, 0) };
        var filters = Ui.Column(8, _search, _category, _count);
        filters.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(filters, Dock.Top);
        left.Children.Add(filters);
        left.Children.Add(Ui.Card(_list, 4, 12));

        var right = Ui.Card(new ScrollViewer { Content = _panel, Padding = new Thickness(0, 0, 10, 0) }, 22);

        var body = new Grid();
        if (OperatingSystem.IsAndroid())
        {
            body.RowDefinitions = new RowDefinitions("200,*");
            Grid.SetRow(right, 1);
            right.Margin = new Thickness(0, 10, 0, 0);
            left.Margin = new Thickness(0);
        }
        else
        {
            body.ColumnDefinitions = new ColumnDefinitions("300,*");
            Grid.SetColumn(right, 1);
        }
        body.Children.Add(left);
        body.Children.Add(right);

        var page = new DockPanel();
        var header = Ui.Column(4, Ui.Text("All Tools", 26, FontWeight.Bold),
            Ui.Text($"{state.Host.Tools.All.Count} tools for text, data, images, PDFs, media and more. They all run on this {state.Platform.DeviceNoun}.", 13, opacity: 0.55, wrap: TextWrapping.Wrap));
        header.Margin = new Thickness(0, 0, 0, 16);
        DockPanel.SetDock(header, Dock.Top);
        page.Children.Add(header);
        page.Children.Add(body);
        Content = page;

        _live = new DispatcherTimer(TimeSpan.FromMilliseconds(280), DispatcherPriority.Background, (_, _) => { _live!.Stop(); Run(live: true); });
        Filter();
        if (_list.ItemCount > 0) _list.SelectedIndex = 0;
        state.EnginesChanged += () => { var id = _tool?.Id; Filter(); if (id != null) Select(id); };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers.HasFlag(KeyModifiers.Control)) { Run(live: false); e.Handled = true; }
        };
    }

    private void Filter()
    {
        var q = _search.Text?.Trim() ?? "";
        var cat = _category.SelectedIndex > 0 ? _category.SelectedItem as string : null;
        var tools = (q.Length > 0 ? _state.Host.Tools.Search(q) : _state.Host.Tools.All.OrderBy(t => t.Category).ThenBy(t => t.Name))
            .Where(t => cat is null || t.Category == cat).ToList();
        _list.ItemsSource = tools;
        _count.Text = $"{tools.Count} tools";
        if (_tool != null && tools.Contains(_tool)) _list.SelectedItem = _tool;
    }

    /// <summary>Opens a tool, optionally with files or text already filled in, or a result to show.</summary>
    public void Select(string id, IReadOnlyList<string>? files = null, string? text = null, string? output = null)
    {
        var tool = _state.Host.Tools.Find(id);
        if (tool is null) return;
        _search.Text = "";
        _category.SelectedIndex = 0;
        Filter();
        _list.SelectedItem = tool;
        _list.ScrollIntoView(tool);
        Show(tool);
        if (files != null) AddFiles(files);
        if (text != null && _input != null) _input.Text = text;
        if (output != null) _output.Text = output;
        else if (text != null) Run(live: true);
    }

    public void DragOver(DragEventArgs e) => e.DragEffects = _tool?.Input is ToolInput.File or ToolInput.Files or ToolInput.Folder ? DragDropEffects.Copy : DragDropEffects.None;

    public void AddFiles(IEnumerable<string> paths)
    {
        if (_tool is null || _fileList is null) return;
        if (_tool.Input == ToolInput.File) _files.Clear();
        foreach (var p in paths)
            if (!_files.Contains(p)) _files.Add(p);
        if (_tool.Input == ToolInput.File && _files.Count > 1) _files.RemoveRange(1, _files.Count - 1);
        RefreshFiles();
    }

    private void Show(ITool tool)
    {
        _tool = tool;
        _files.Clear();
        _values.Clear();
        _output.Text = "";
        _outputFiles.Children.Clear();
        _error.Text = "";
        _input = null;
        _fileList = null;
        foreach (var reused in new Control[] { _output, _outputFiles, _error })
            (reused.Parent as Panel)?.Children.Remove(reused);

        var panel = new StackPanel { Spacing = 14 };
        panel.Children.Add(Ui.Column(4, Ui.Caption(tool.Category), Ui.Text(tool.Name, 22, FontWeight.Bold)));

        switch (tool.Input)
        {
            case ToolInput.Text:
                _input = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 150, MaxHeight = 360, PlaceholderText = "Paste or type here", Classes = { "code" } };
                _input.TextChanged += (_, _) => Live();
                panel.Children.Add(Section("Input", _input));
                break;
            case ToolInput.File or ToolInput.Files or ToolInput.Folder:
            {
                _fileList = new StackPanel { Spacing = 4 };
                var add = Ui.Button(tool.Input == ToolInput.File ? "Choose file…" : "Add files…", async () => AddFiles(await Files.PickAsync(this, tool.Input != ToolInput.File)));
                var buttons = Ui.Row(8, add);
                if (tool.Input == ToolInput.Folder && !OperatingSystem.IsAndroid())
                    buttons.Children.Add(Ui.Button("Add folder…", async () => { if (await Files.PickFolderAsync(this) is { } f) AddFiles([f]); }));
                buttons.Children.Add(Ui.Ghost("Clear", () => { _files.Clear(); RefreshFiles(); }));
                panel.Children.Add(Section(tool.Input == ToolInput.File ? "File" : "Files", Ui.Column(8, _fileList, buttons)));
                RefreshFiles();
                break;
            }
        }

        if (tool.Params.Count > 0)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), RowDefinitions = new RowDefinitions(string.Join(",", tool.Params.Select(_ => "Auto"))) };
            for (var i = 0; i < tool.Params.Count; i++)
            {
                var p = tool.Params[i];
                var label = Ui.Text(p.Label, 12.5, opacity: 0.75);
                label.VerticalAlignment = VerticalAlignment.Center;
                label.Margin = new Thickness(0, 4, 16, 4);
                Grid.SetRow(label, i);
                grid.Children.Add(label);
                var editor = Editor(p);
                editor.Margin = new Thickness(0, 4);
                Grid.SetRow(editor, i);
                Grid.SetColumn(editor, 1);
                grid.Children.Add(editor);
            }
            panel.Children.Add(Section("Options", grid));
        }

        _run = Ui.Primary(tool.Input is ToolInput.Text or ToolInput.None ? "Run" : "Run on files", () => Run(live: false));
        _run.Padding = new Thickness(22, 8);
        panel.Children.Add(Ui.Row(12, _run, Ui.Text(OperatingSystem.IsAndroid() ? "" : "Ctrl + Enter", 11.5, opacity: 0.4)));
        panel.Children.Add(_error);

        var copy = Ui.Ghost("Copy", async () =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } cb && !string.IsNullOrEmpty(_output.Text))
                await cb.SetTextAsync(_output.Text);
        });
        var outHead = new DockPanel();
        DockPanel.SetDock(copy, Dock.Right);
        outHead.Children.Add(copy);
        outHead.Children.Add(Ui.Caption("Result"));
        panel.Children.Add(Ui.Column(8, outHead, _output, _outputFiles));
        _panel.Content = panel;

        if (tool.Input == ToolInput.None) Run(live: true);
    }

    private static Control Section(string title, Control body) => Ui.Column(8, Ui.Caption(title), body);

    private Control Editor(ToolParam p)
    {
        switch (p.Type)
        {
            case ParamType.Bool:
            {
                var t = new ToggleSwitch { IsChecked = p.Default?.ToLowerInvariant() is "true" or "1" or "yes", OnContent = "", OffContent = "" };
                t.IsCheckedChanged += (_, _) => Live();
                _values[p.Name] = () => t.IsChecked == true ? "true" : "false";
                return t;
            }
            case ParamType.Choice when p.Choices is { Count: > 0 }:
            {
                var c = new ComboBox { ItemsSource = p.Choices, HorizontalAlignment = HorizontalAlignment.Left };
                var index = p.Choices.ToList().FindIndex(x => string.Equals(x, p.Default, StringComparison.OrdinalIgnoreCase));
                c.SelectedIndex = Math.Max(0, index);
                c.SelectionChanged += (_, _) => Live();
                _values[p.Name] = () => c.SelectedItem as string ?? "";
                return c;
            }
            case ParamType.Number:
            {
                var n = new TextBox { Text = p.Default ?? "", Width = 160, HorizontalAlignment = HorizontalAlignment.Left };
                if (p.Min is { } min || p.Max is not null)
                    ToolTip.SetTip(n, $"{(p.Min is { } a ? a.ToString(CultureInfo.InvariantCulture) : "")} to {(p.Max is { } b ? b.ToString(CultureInfo.InvariantCulture) : "")}");
                n.TextChanged += (_, _) => Live();
                _values[p.Name] = () => n.Text ?? "";
                return n;
            }
            default:
            {
                var t = new TextBox { Text = p.Default ?? "", MinWidth = 220 };
                t.TextChanged += (_, _) => Live();
                _values[p.Name] = () => t.Text ?? "";
                return t;
            }
        }
    }

    private void RefreshFiles()
    {
        if (_fileList is null) return;
        _fileList.Children.Clear();
        if (_files.Count == 0)
        {
            _fileList.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderBrush = Halo.White(0.16),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14),
                Background = Halo.White(0.03),
                Child = Ui.Text(OperatingSystem.IsAndroid() ? "No files yet." : "Drop files here, or choose them below.", 12.5, opacity: 0.5),
            });
            return;
        }
        foreach (var f in _files)
        {
            var path = f;
            var remove = new Button { Content = Icons.Make(Icons.X, 11), Classes = { "ghost" }, Padding = new Thickness(4) };
            remove.Click += (_, _) => { _files.Remove(path); RefreshFiles(); };
            var row = new DockPanel();
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            var ext = Directory.Exists(f) ? "folder" : Path.GetExtension(f);
            row.Children.Add(Ui.Row(8, Ui.Chip(ext.Length == 0 ? "file" : ext), Ui.Text(Path.GetFileName(f.TrimEnd('/', '\\')), 12.5), Ui.Text(Ui.Size(AppState.SizeOf(f)), 11.5, opacity: 0.4)));
            _fileList.Children.Add(row);
        }
    }

    private void Live()
    {
        if (_tool?.Input is ToolInput.Text or ToolInput.None)
        {
            _live.Stop();
            _live.Start();
        }
    }

    private async void Run(bool live)
    {
        if (_tool is not { } tool) return;
        _error.Text = "";
        var values = _values.ToDictionary(v => v.Key, v => v.Value());
        if (tool.Input is ToolInput.File or ToolInput.Files or ToolInput.Folder)
        {
            if (live) return;
            if (_files.Count == 0) { _error.Text = "Add a file first."; return; }
            _run!.IsEnabled = false;
            _outputFiles.Children.Clear();
            _output.Text = "Working…";
            try
            {
                var result = await _state.RunTool(tool, new ToolRequest(null, _files.ToList(), values, null), toast: false);
                ShowResult(result);
            }
            catch (Exception e)
            {
                _output.Text = "";
                _error.Text = e is ToolException ? e.Message : $"Something went wrong: {e.Message}";
            }
            finally { _run.IsEnabled = true; }
            return;
        }

        if (tool.Input == ToolInput.Text && string.IsNullOrEmpty(_input?.Text) && live) { _output.Text = ""; return; }
        _running?.Cancel();
        var cts = _running = new CancellationTokenSource();
        try
        {
            var text = _input?.Text;
            var folder = _state.OutputFolder ?? _state.Platform.Downloads ?? Path.GetTempPath();
            var result = await Task.Run(() => tool.RunAsync(new ToolRequest(text, null, values, folder), cts.Token));
            if (cts.IsCancellationRequested) return;
            ShowResult(result);
        }
        catch (Exception e) when (!cts.IsCancellationRequested)
        {
            _output.Text = "";
            _error.Text = e is ToolException ? e.Message : $"Something went wrong: {e.Message}";
        }
        catch (OperationCanceledException) { }
    }

    private void ShowResult(ToolResult? result)
    {
        _outputFiles.Children.Clear();
        if (result is null) return;
        _output.Text = result.Text ?? (result.Files.Count > 0 ? $"Wrote {AppState.Plural(result.Files.Count, "file")}." : "Done.");
        foreach (var f in result.Files.Take(50))
        {
            var path = f;
            var show = Ui.Ghost(OperatingSystem.IsAndroid() ? "Save a copy" : "Show", () => _state.Platform.Reveal(path));
            var open = Ui.Ghost("Open", () => _state.Platform.Open(path));
            var row = new DockPanel();
            var buttons = Ui.Row(0, open, show);
            DockPanel.SetDock(buttons, Dock.Right);
            row.Children.Add(buttons);
            row.Children.Add(Ui.Row(8, Ui.Chip(Path.GetExtension(f)), Ui.Text(Path.GetFileName(f), 12.5), Ui.Text(Ui.Size(AppState.SizeOf(f)), 11.5, opacity: 0.4)));
            _outputFiles.Children.Add(row);
        }
    }
}
