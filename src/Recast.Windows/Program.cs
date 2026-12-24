using System.IO.Pipes;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using Recast.Host;
using Forms = System.Windows.Forms;

namespace Recast.Windows;

internal static class Program
{
    public const string QuitWord = "|quit"; // no path can hold a bar
    private static readonly string Id = "Recast-" + Environment.UserName;

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--quit")) { Forward([QuitWord], 500); return 0; } // the installer and uninstaller ask this
        var background = args.Contains("--background");
        var files = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).Select(System.IO.Path.GetFullPath).ToList();

        // One app: a second launch hands its files to the first and quits.
        using var mutex = new Mutex(true, @"Local\" + Id, out var first);
        if (!first && Forward(files, 3000)) return 0;

        try { CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show("Recast needs the Microsoft Edge WebView2 Runtime, which is missing on this PC. Run the Recast installer again to add it.", "Recast", MessageBoxButton.OK, MessageBoxImage.Information);
            return 2;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var recast = new RecastApp(app, first ? Id : null);
        app.Startup += async (_, _) => await recast.Start(files, background);
        return app.Run();
    }

    private static bool Forward(IReadOnlyList<string> files, int wait)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Id, PipeDirection.Out);
            pipe.Connect(wait);
            using var writer = new StreamWriter(pipe);
            writer.Write(string.Join('\n', files));
            return true;
        }
        catch (Exception e) when (e is TimeoutException or IOException) { return false; }
    }
}

/// <summary>Ties the window, the drop tray, the notification-area icon and the engines together.</summary>
internal sealed class RecastApp : IShell, IDisposable
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private static readonly string[] MenuKeys = [@"Software\Classes\*\shell\Recast", @"Software\Classes\Directory\shell\Recast"];
    private static readonly string Exe = Environment.ProcessPath!;

    private readonly Application _app;
    private readonly string? _pipe;
    private readonly RecastHost _host;
    private readonly MainWindow _window;
    private readonly DropTray _tray = new();
    private readonly Forms.NotifyIcon _icon = new();
    private readonly List<string> _arriving = [];
    private readonly DispatcherTimer _arrive = new() { Interval = TimeSpan.FromMilliseconds(350) };

    public RecastApp(Application app, string? pipe)
    {
        _app = app;
        _pipe = pipe;
        _host = new RecastHost(this);
        _window = new MainWindow(_host);
        app.SessionEnding += (_, _) => _window.KeepRunning = false;
        _arrive.Tick += (_, _) => { _arrive.Stop(); var files = _arriving.ToList(); _arriving.Clear(); if (files.Count > 0) _host.Incoming(files); };

        _tray.Saves = _host.Saves;
        _tray.Asked += (id, files) => { if (_host.Ready) _host.AskPlan(id, files); else _tray.ShowPlan(Plain(id, files)); };
        _tray.Dropped += (files, target) =>
        {
            if (target is not null && _host.Ready) { _host.StartFromTray(files, target); return; }
            _window.Bring();
            _host.Incoming(files, target);
        };
        _tray.Cancelled += _host.CancelFromTray;
        _tray.Reveal += Reveal;
        _tray.Another += () => { _window.Bring(); _host.Navigate("#/drop"); };
        _host.Tray += (kind, data) => _app.Dispatcher.BeginInvoke(() => { if (kind == "plan") _tray.ShowPlan(data); else _tray.ShowState(data); });
        _window.HotkeyPressed += () =>
        {
            var selected = Native.SelectedInExplorer();
            _window.Bring();
            if (selected.Count > 0) _host.Incoming(selected); else _host.Navigate("#/drop");
        };
        _window.HiddenByUser += () =>
        {
            var note = System.IO.Path.Combine(LocalFolder, "seen-tray-note");
            if (File.Exists(note)) return;
            Directory.CreateDirectory(LocalFolder);
            File.WriteAllText(note, "");
            _icon.ShowBalloonTip(5000, "Recast is still here", "Drag a file out of a folder to convert it. Quit from this icon.", Forms.ToolTipIcon.None);
        };
    }

    private static string LocalFolder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Recast");

    // Before the interface is up, the engines on this PC answer alone.
    private System.Text.Json.Nodes.JsonObject Plain(int id, IReadOnlyList<string> files)
    {
        var plan = _host.Plan(files);
        var node = System.Text.Json.JsonSerializer.SerializeToNode(new { id, kind = Planning.KindOf(files[0]), formats = plan.Formats.Where(f => f.Fields is null), actions = plan.Actions.Where(a => a.Fields is null && a.Blocked is null) }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        return node.AsObject();
    }

    public async Task Start(IReadOnlyList<string> files, bool background)
    {
        if (_pipe is not null) _ = Task.Run(Listen);
        BuildIcon();
        if (!background) _window.Show();
        if (files.Count > 0) Arrive(files);
        _tray.Watching = _host.EdgeTray;
        if (_host.Hotkey) _window.Hotkey(true);
        try { await _window.Start(System.IO.Path.Combine(LocalFolder, "WebView2")); }
        catch (Exception e)
        {
            MessageBox.Show($"Recast couldn't start its window. {e.Message}", "Recast", MessageBoxButton.OK, MessageBoxImage.Error);
            _app.Shutdown(3);
            return;
        }
        await FirstRun();
    }

    /// <summary>Downloads the engines ticked in the installer.</summary>
    private async Task FirstRun()
    {
        var list = System.IO.Path.Combine(AppContext.BaseDirectory, "engines-on-first-run.txt");
        if (!File.Exists(list)) return;
        var ids = await File.ReadAllLinesAsync(list);
        try { File.Delete(list); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        await _host.GetEngines(ids.Select(i => i.Trim()).Where(i => i.Length > 0));
    }

    private void BuildIcon()
    {
        _icon.Icon = new System.Drawing.Icon(Application.GetResourceStream(new Uri("pack://application:,,,/Recast;component/Recast.ico"))!.Stream, Forms.SystemInformation.SmallIconSize);
        _icon.Text = "Recast";
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) _window.Bring(); };
        _icon.BalloonTipClicked += (_, _) => _window.Bring();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Recast", null, (_, _) => _window.Bring());
        menu.Items.Add("Convert files...", null, async (_, _) => { if (await PickFiles([]) is { Count: > 0 } files) { _window.Bring(); _host.Incoming(files); } });
        menu.Items.Add("Watched folders", null, (_, _) => { _window.Bring(); _host.Navigate("#/watched"); });
        menu.Items.Add("Settings", null, (_, _) => { _window.Bring(); _host.Navigate("#/settings"); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit Recast", null, (_, _) => Quit());
        _icon.ContextMenuStrip = menu;
        _icon.Visible = true;
    }

    private void Quit()
    {
        _window.KeepRunning = false;
        _icon.Visible = false;
        _app.Shutdown();
    }

    /// <summary>Explorer starts Recast once for every selected file, so files that arrive together are gathered first.</summary>
    private void Arrive(IReadOnlyList<string> files)
    {
        _arriving.AddRange(files.Where(f => File.Exists(f) || Directory.Exists(f)));
        _arrive.Stop();
        _arrive.Start();
    }

    private async Task Listen()
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(_pipe!, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe);
                var files = (await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
                _ = _app.Dispatcher.BeginInvoke(() => { if (files is [Program.QuitWord]) { Quit(); return; } _window.Bring(); Arrive(files); });
            }
            catch (IOException) { await Task.Delay(200); }
        }
    }

    /* ---------- IShell ---------- */

    public string Platform => "windows";
    public string Version => typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "";
    public string? UserName => null;
    public bool CanSaveBeside => true;
    private static string Downloads => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    public string DefaultOutput => System.IO.Path.Combine(Downloads, "Recast");
    public IReadOnlyList<string> UsualFolders => [Downloads, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)];

    private Task<T> OnWindow<T>(Func<T> run) => _app.Dispatcher.InvokeAsync(run).Task;

    public Task<IReadOnlyList<string>> PickFiles(IReadOnlyList<string> extensions) => OnWindow<IReadOnlyList<string>>(() =>
    {
        var dialog = new OpenFileDialog { Multiselect = true, Title = "Choose files", Filter = extensions.Count == 0 ? "All files|*.*" : $"Files Recast can open|{string.Join(';', extensions.Select(e => $"*.{e}"))}|All files|*.*" };
        return dialog.ShowDialog(_window.IsVisible ? _window : null) == true ? dialog.FileNames : [];
    });

    public Task<string?> PickFolder() => OnWindow(() =>
    {
        var dialog = new OpenFolderDialog { Title = "Choose a folder" };
        return dialog.ShowDialog(_window) == true ? dialog.FolderName : null;
    });

    public Task<string?> PickSave(string name) => OnWindow(() =>
    {
        var dialog = new SaveFileDialog { FileName = name, InitialDirectory = Downloads, Filter = $"{System.IO.Path.GetExtension(name).TrimStart('.').ToUpperInvariant()}|*{System.IO.Path.GetExtension(name)}|All files|*.*" };
        return dialog.ShowDialog(_window) == true ? dialog.FileName : null;
    });

    public void Reveal(string path) { if (File.Exists(path) || Directory.Exists(path)) Native.ShowInExplorer(path); }
    public void Open(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { Reveal(path); } // nothing opens this format
    }
    public void Share(IReadOnlyList<string> paths) => Reveal(paths[0]);
    public void Written(IReadOnlyList<string> paths) { }

    public void Window(string action) => _app.Dispatcher.BeginInvoke(() =>
    {
        switch (action)
        {
            case "minimize": _window.WindowState = WindowState.Minimized; break;
            case "maximize": _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; break;
            case "close": _window.Close(); break;
        }
    });

    public void Theme(string look, string mode) => _app.Dispatcher.BeginInvoke(() => { _window.Paint(Windows.Theme.Of(look, mode)); _tray.Use(look, mode); });

    public bool GetSwitch(string key)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key == "startup" ? RunKey : MenuKeys[0]);
        return key == "startup" ? k?.GetValue("Recast") is string : k is not null;
    }

    public void SetSwitch(string key, bool on)
    {
        switch (key)
        {
            case "startup":
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    if (on) k.SetValue("Recast", $"\"{Exe}\" --background"); else k.DeleteValue("Recast", false);
                break;
            case "contextMenu":
                foreach (var path in MenuKeys)
                {
                    Registry.CurrentUser.DeleteSubKeyTree(path, false);
                    if (!on) continue;
                    using var k = Registry.CurrentUser.CreateSubKey(path);
                    k.SetValue("", "Convert with Recast");
                    k.SetValue("Icon", $"\"{Exe}\",0");
                    k.SetValue("MultiSelectModel", "Player");
                    using var command = k.CreateSubKey("command");
                    command.SetValue("", $"\"{Exe}\" \"%1\"");
                }
                Native.AssociationsChanged();
                break;
            case "edgeTray": _app.Dispatcher.BeginInvoke(() => _tray.Watching = on); break;
            case "hotkey":
                if (!_app.Dispatcher.Invoke(() => _window.Hotkey(on))) throw new InvalidOperationException("Another app already uses Ctrl Shift Space.");
                break;
        }
    }

    public void Dispose()
    {
        _icon.Dispose();
        _host.DisposeAsync().AsTask().Wait(3000);
    }
}
