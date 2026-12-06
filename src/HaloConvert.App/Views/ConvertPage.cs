using Avalonia.Platform.Storage;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using HaloConvert.Controls;
using HaloConvert.Services;
using Tools.Core.Toolkit;

namespace HaloConvert.Views;

/// <summary>The drop target: drop or pick files, and the ring of formats opens.</summary>
public sealed class ConvertPage : UserControl
{
    private readonly AppState _state;
    private readonly MainView _main;
    private readonly RingBuilder _rings;
    private readonly RadialRing _ring = new();
    private readonly Canvas _stage = new() { ClipToBounds = false };
    private readonly Control _empty;
    private readonly StackPanel _queueList = new() { Spacing = 2 };
    private readonly TextBlock _queueSummary = Ui.Text("", 11.5, opacity: 0.5);
    private readonly StackPanel _recent = new() { Spacing = 2 };
    private readonly WrapPanel _chips = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _faceToggle;
    private readonly TextBlock _faceLabel = Ui.Text("", 12, FontWeight.SemiBold);
    private readonly StackPanel _ringBar;
    private readonly TextBlock _hint = Ui.Text("", 12, opacity: 0.55);

    private IReadOnlyList<string> _files = [];
    private IReadOnlyList<string>? _dragFiles;
    private IReadOnlyList<RingChoice> _choices = [];
    private bool _back;
    private Point? _ringAt;

    public bool HasFiles => _files.Count > 0;
    public IReadOnlyList<string> CurrentFiles => _files;

    public ConvertPage(AppState state, MainView main)
    {
        _state = state;
        _main = main;
        _rings = new RingBuilder(state);

        var title = Ui.Text("Convert", 26, FontWeight.Bold);
        var subtitle = Ui.Text(OperatingSystem.IsAndroid()
            ? "Pick files and a ring of formats opens. Nothing is uploaded."
            : "Drag files anywhere into this window. A ring of formats opens right under your cursor.", 13, opacity: 0.55, wrap: TextWrapping.Wrap);

        // Empty state.
        var choose = Ui.Primary("Choose files…", async () => SetFiles(await Files.PickAsync(this)));
        choose.Padding = new Thickness(18, 9);
        var browse = Ui.Button("Browse all tools", () => _main.Navigate("tools"));
        browse.Padding = new Thickness(18, 9);
        _empty = new StackPanel
        {
            Spacing = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new LogoMark { Size = 120, HorizontalAlignment = HorizontalAlignment.Center },
                Center(Ui.Text("Drop files to convert", 22, FontWeight.Bold)),
                Center(Ui.Text("Images, PDFs, documents, audio, video, data and archives.", 13, opacity: 0.55)),
                Center(Ui.Row(10, choose, browse)),
                Center(_recent),
            },
        };
        _recent.Margin = new Thickness(0, 18, 0, 0);
        _recent.Width = 420;

        // Ring and its controls.
        _ring.R0 = 74; _ring.R1 = 162; _ring.Corner = 14; _ring.SubWidth = 60; _ring.SubGap = 10; _ring.PresetSpan = 30;
        _ring.Invoked += (slice, preset) => Invoke(slice, preset);
        _stage.Children.Add(_ring);
        _faceToggle = new Border
        {
            CornerRadius = new CornerRadius(8),
            Background = Halo.White(0.08),
            BorderBrush = Halo.White(0.12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 6),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = Ui.Row(6, Icons.Make(Icons.Flip, 13), _faceLabel),
        };
        _faceToggle.PointerReleased += (_, _) => Flip();
        var clear = Ui.Button("Clear", Clear);
        var add = Ui.Button("Add files…", async () => SetFiles([.. _files, .. await Files.PickAsync(this)]));
        _ringBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children = { _faceToggle, add, clear },
        };

        var stageHost = new Panel { ClipToBounds = false };
        stageHost.Children.Add(_empty);
        stageHost.Children.Add(_stage);
        var top = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Top, Children = { _chips, _hint } };
        _hint.HorizontalAlignment = HorizontalAlignment.Center;
        stageHost.Children.Add(top);
        _ringBar.VerticalAlignment = VerticalAlignment.Bottom;
        _ringBar.Margin = new Thickness(0, 0, 0, 6);
        stageHost.Children.Add(_ringBar);
        stageHost.SizeChanged += (_, _) => PlaceRing();
        _stageHost = stageHost;

        // Queue.
        var clearDone = new Button { Content = "Clear", Classes = { "ghost" }, Padding = new Thickness(6, 2), FontSize = 12 };
        clearDone.Click += (_, _) => _state.ClearFinished();
        var queueHead = new DockPanel();
        DockPanel.SetDock(clearDone, Dock.Right);
        queueHead.Children.Add(clearDone);
        queueHead.Children.Add(Ui.Column(1, Ui.Text("Queue", 15, FontWeight.Bold), _queueSummary));
        var queue = Ui.Card(new DockPanel
        {
            Children =
            {
                WithDock(queueHead, Avalonia.Controls.Dock.Top),
                new ScrollViewer { Content = _queueList, Margin = new Thickness(0, 10, 0, 0) },
            },
        }, 14);

        var body = new Grid();
        if (OperatingSystem.IsAndroid())
        {
            body.RowDefinitions = new RowDefinitions("*,200");
            Grid.SetRow(queue, 1);
            queue.Margin = new Thickness(0, 10, 0, 0);
        }
        else
        {
            body.ColumnDefinitions = new ColumnDefinitions("*,300");
            Grid.SetColumn(queue, 1);
            queue.Margin = new Thickness(18, 0, 0, 0);
        }
        body.Children.Add(stageHost);
        body.Children.Add(queue);

        var page = new DockPanel();
        var header = Ui.Column(4, title, subtitle);
        header.Margin = new Thickness(0, 0, 0, 16);
        page.Children.Add(WithDock(header, Avalonia.Controls.Dock.Top));
        page.Children.Add(body);
        Content = page;

        state.QueueChanged += RefreshQueue;
        state.HistoryChanged += RefreshRecent;
        state.EnginesChanged += () => { if (HasFiles) Rebuild(); };
        RefreshQueue();
        RefreshRecent();
        Show(false);

        KeyDown += (_, e) => { if (e.Key == Key.Tab && HasFiles) { Flip(); e.Handled = true; } };
        Focusable = true;
    }

    private readonly Panel _stageHost;

    private static Control Center(Control c) { c.HorizontalAlignment = HorizontalAlignment.Center; return c; }
    private static Control WithDock(Control c, Avalonia.Controls.Dock d) { DockPanel.SetDock(c, d); return c; }

    private void Show(bool ring)
    {
        _empty.IsVisible = !ring;
        _stage.IsVisible = ring;
        _ringBar.IsVisible = ring && _dragFiles is null;
        _chips.IsVisible = ring;
        _hint.IsVisible = ring;
    }

    // ---------- Files and the ring ----------

    public void SetFiles(IReadOnlyList<string> files)
    {
        _files = files.Where(f => File.Exists(f) || Directory.Exists(f)).Distinct().ToList();
        _back = false;
        _ringAt = null;
        if (_files.Count == 0) { Clear(); return; }
        Rebuild();
        _ring.Bloom();
        Focus();
    }

    public void Clear()
    {
        _files = [];
        _dragFiles = null;
        _ring.Slices = [];
        _chips.Children.Clear();
        Show(false);
    }

    public void Flip()
    {
        if (!HasFiles) return;
        _back = !_back;
        Rebuild();
        _ring.Bloom();
    }

    private IReadOnlyList<string> Working => _dragFiles ?? _files;

    private void Rebuild()
    {
        var files = Working;
        _choices = _back ? _rings.Back(files) : _rings.Front(files);
        _ring.Slices = _choices.Select(RingBuilder.ToSlice).ToList();
        var total = files.Sum(AppState.SizeOf);
        _ring.CenterTitle = AppState.Describe(files);
        _ring.CenterSubtitle = Ui.Size(total);
        _ring.CenterHint = _dragFiles != null ? "Drop on a slice" : OperatingSystem.IsAndroid() ? "" : _back ? "⇥ Tab: Formats" : "⇥ Tab to Flip";
        _faceLabel.Text = _back ? "Show formats" : "Show actions";
        _hint.Text = _choices.Count == 0 ? "Nothing can open these files yet. Try the actions side, or install an engine."
            : _choices.FirstOrDefault(c => c.DimReason != null)?.DimReason is { } dim ? $"Dim slices: {dim}"
            : _back ? "Actions run on every file. Hover a slice for options." : "Click a slice to convert. Hover for quality options.";

        _chips.Children.Clear();
        foreach (var f in files.Take(6))
        {
            var chip = Ui.Row(6, Ui.Chip(Path.GetExtension(f)), Ui.Text(Path.GetFileName(f), 12, opacity: 0.8));
            chip.Margin = new Thickness(6, 2);
            _chips.Children.Add(chip);
        }
        if (files.Count > 6) _chips.Children.Add(Ui.Text($"+{files.Count - 6} more", 12, opacity: 0.5));
        Show(true);
        PlaceRing();
    }

    private void PlaceRing()
    {
        _ring.Measure(Size.Infinity);
        var size = _ring.DesiredSize;
        var host = _stageHost.Bounds.Size;
        var at = _ringAt ?? new Point(host.Width / 2, host.Height / 2 + 6);
        // Keep the ring itself (not its fan-out margin) inside the stage.
        var margin = _ring.R1 + 4;
        var x = Math.Clamp(at.X, Math.Min(margin, host.Width / 2), Math.Max(host.Width - margin, host.Width / 2));
        var y = Math.Clamp(at.Y, Math.Min(margin + 30, host.Height / 2), Math.Max(host.Height - margin - 40, host.Height / 2));
        Canvas.SetLeft(_ring, x - size.Width / 2);
        Canvas.SetTop(_ring, y - size.Height / 2);
    }

    // ---------- Drag and drop ----------

    public void DragOver(DragEventArgs e)
    {
        if (_dragFiles is null)
        {
            var paths = Files.InDrag(e).Select(i => i.TryGetLocalPath()).OfType<string>().ToList();
            if (paths.Count == 0) return;
            _dragFiles = paths;
            _back = false;
            _ringAt = e.GetPosition(_stageHost);
            Rebuild();
            _ring.Bloom();
        }
        _ring.Track(e.GetPosition(_ring));
    }

    public void DragLeft()
    {
        if (_dragFiles is null) return;
        _dragFiles = null;
        if (HasFiles) Rebuild(); else Clear();
    }

    public void Dropped(IReadOnlyList<string> paths, DragEventArgs e)
    {
        var (slice, preset) = _ring.HitTest(e.GetPosition(_ring));
        _dragFiles = null;
        _files = paths;
        if (slice is { } s && s < _choices.Count && _choices[s].DimReason is null)
        {
            Rebuild();
            Invoke(s, preset ?? _choices[s].DefaultPreset);
            return;
        }
        Rebuild();
        Focus();
    }

    // ---------- Running a choice ----------

    /// <summary>Runs a slice as if it were clicked (used by the screenshot tool).</summary>
    public void InvokeForTest(int slice, int preset) => Invoke(slice, preset);

    private async void Invoke(int slice, int preset)
    {
        if (slice >= _choices.Count) return;
        var files = _files;
        switch (_choices[slice])
        {
            case ConvertChoice convert:
            {
                var variant = convert.Variants[Math.Clamp(preset, 0, convert.Variants.Count - 1)];
                _state.Convert(files, variant, $"{AppState.Describe(files)} → {convert.Label}");
                Clear();
                break;
            }
            case MoreChoice more:
                ShowMore(more);
                break;
            case ActionChoice action:
            {
                var tool = _state.Host.Tools.Find(action.ToolId);
                if (tool is null) return;
                if (action.NeedsForm)
                {
                    _main.OpenTool(tool.Id, files);
                    return;
                }
                var values = action.Variants[Math.Clamp(preset, 0, action.Variants.Count - 1)];
                var input = tool.Input == ToolInput.File ? [files[0]] : files;
                Clear();
                var result = await _state.RunTool(tool, new ToolRequest(null, input, values, null));
                if (result is { Files.Count: 0, Text: { Length: > 0 } text })
                    _main.OpenTool(tool.Id, input, null, text);
                break;
            }
        }
    }

    private void ShowMore(MoreChoice more)
    {
        var menu = new ContextMenu { Placement = PlacementMode.Pointer };
        foreach (var c in more.Rest)
        {
            var item = new MenuItem { Header = $"Convert to {c.Label}" };
            var choice = c;
            item.Click += (_, _) =>
            {
                var files = _files;
                _state.Convert(files, choice.Variants[choice.DefaultPreset], $"{AppState.Describe(files)} → {choice.Label}");
                Clear();
            };
            menu.Items.Add(item);
        }
        menu.Open(_ring);
    }

    // ---------- Queue and recent ----------

    private void RefreshQueue()
    {
        _queueList.Children.Clear();
        var items = _state.Queue.ToList();
        var active = items.Count(i => i.State is WorkState.Running or WorkState.Waiting);
        _queueSummary.Text = items.Count == 0 ? "Nothing yet" : active > 0 ? $"{items.Count - active} of {items.Count} done" : $"{items.Count} finished";
        if (items.Count == 0)
        {
            var empty = Ui.Text("Converted files show up here. Results are saved next to the originals unless you pick a folder in General.", 12, opacity: 0.45, wrap: TextWrapping.Wrap);
            _queueList.Children.Add(empty);
            return;
        }
        foreach (var item in items.Take(40))
            _queueList.Children.Add(QueueRow(item));
    }

    private Control QueueRow(WorkItem item)
    {
        var status = item.State switch
        {
            WorkState.Done => Ui.Status("Done", Halo.Green),
            WorkState.Failed => Ui.Status("Failed", Halo.Red),
            WorkState.Cancelled => Ui.Status("Cancelled", Avalonia.Media.Colors.Gray),
            WorkState.Waiting => Ui.Status("Waiting", Avalonia.Media.Colors.Gray),
            _ => (Control)Ui.Text($"{item.Progress:P0}", 12, FontWeight.SemiBold, 0.8),
        };
        var head = new DockPanel();
        DockPanel.SetDock(status, Avalonia.Controls.Dock.Right);
        head.Children.Add(status);
        head.Children.Add(Ui.Text(item.Title, 12.5, FontWeight.SemiBold));
        var col = Ui.Column(3, head, Ui.Text(item.Detail, 11.5, opacity: 0.5));
        if (item.State is WorkState.Running or WorkState.Waiting)
            col.Children.Add(new ProgressBar { Minimum = 0, Maximum = 1, Value = item.Progress, IsIndeterminate = item.State == WorkState.Waiting || item.Progress == 0 });
        var b = new Button { Content = col, Classes = { "row" }, Padding = new Thickness(8, 7) };
        ToolTip.SetTip(b, item.Error ?? (item.Outputs.Count > 0 ? "Show in folder" : null));
        b.Click += (_, _) =>
        {
            if (item.Outputs.Count > 0) _state.Platform.Reveal(item.Outputs[0]);
            else if (item.State is WorkState.Running or WorkState.Waiting) item.Cancel?.Invoke();
        };
        return b;
    }

    private void RefreshRecent()
    {
        _recent.Children.Clear();
        var entries = _state.Host.Data.History.Load().Entries.OrderByDescending(e => e.Time).Where(e => e.Error is null && e.Output != null).Take(4).ToList();
        if (entries.Count == 0) return;
        _recent.Children.Add(Ui.Caption("Recent"));
        foreach (var e in entries)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            row.Children.Add(Ui.Chip(Path.GetExtension(e.Output!)));
            var name = Ui.Column(0, Ui.Text(Path.GetFileName(e.Source), 12.5, FontWeight.Medium),
                Ui.Text($"{HistoryPage.When(e.Time)} · {AppState.Savings(e.InputBytes, e.OutputBytes)}", 11, opacity: 0.45));
            name.Margin = new Thickness(10, 0);
            Grid.SetColumn(name, 1);
            row.Children.Add(name);
            var b = new Button { Content = row, Classes = { "row" } };
            var output = e.Output!;
            b.Click += (_, _) => _state.Platform.Reveal(output);
            _recent.Children.Add(b);
        }
    }
}
