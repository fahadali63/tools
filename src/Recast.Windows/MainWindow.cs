using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Recast.Host;

namespace Recast.Windows;

/// <summary>The window: one WebView2 with the interface, up to the edges. The interface draws the title bar.</summary>
internal sealed class MainWindow : Window
{
    private const string Site = "recast.example", Files = "files.recast.example";
    private readonly WebView2 _web = new();
    private readonly System.Windows.Controls.Border _edge;
    private readonly RecastHost _host;
    private nint _hwnd;

    /// <summary>False lets a close button press really close the window.</summary>
    public bool KeepRunning { get; set; } = true;
    public event Action? HotkeyPressed;
    public event Action? HiddenByUser;

    public MainWindow(RecastHost host)
    {
        _host = host;
        Title = "Recast";
        Width = Math.Min(1280, SystemParameters.WorkArea.Width * 0.92);
        Height = Math.Min(832, SystemParameters.WorkArea.Height * 0.92);
        MinWidth = 420;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // A thin strip above the page keeps the window's top edge for resizing.
        Content = _edge = new System.Windows.Controls.Border { Child = _web, Padding = new Thickness(0, 2, 0, 0) };
        Paint(Theme.Of("prism", IsWindowsDark() ? "dark" : "light"));
        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(_hwnd)!.AddHook(Hook);
            Native.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_FRAMECHANGED);
        };
        StateChanged += (_, _) => _edge.Padding = new Thickness(0, WindowState == WindowState.Maximized ? 0 : 2, 0, 0);
        Closing += (_, e) => { if (!KeepRunning) return; e.Cancel = true; Hide(); HiddenByUser?.Invoke(); };
        host.Send += m => Dispatcher.BeginInvoke(() => Post(m));
    }

    private static bool IsWindowsDark() => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    public void Paint(Theme theme)
    {
        Background = _edge.Background = Theme.B(theme.Canvas);
        var c = Theme.C(theme.Canvas);
        _web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        if (_hwnd != 0) { var dark = theme.Dark ? 1 : 0; Native.DwmSetWindowAttribute(_hwnd, 20, ref dark, 4); }
    }

    /// <summary>Starts the interface. The window doesn't have to be visible for it to work.</summary>
    public async Task Start(string dataFolder)
    {
        new WindowInteropHelper(this).EnsureHandle();
        // Conversions go on while the window is hidden in the notification area.
        var options = new CoreWebView2EnvironmentOptions("--disable-background-timer-throttling --disable-renderer-backgrounding " + Environment.GetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS")) { AreBrowserExtensionsEnabled = false };
        var env = await CoreWebView2Environment.CreateAsync(null, dataFolder, options);
        await _web.EnsureCoreWebView2Async(env);
        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.Settings.IsNonClientRegionSupportEnabled = true;
        core.SetVirtualHostNameToFolderMapping(Site, System.IO.Path.Combine(AppContext.BaseDirectory, "web"), CoreWebView2HostResourceAccessKind.DenyCors);
        core.AddWebResourceRequestedFilter($"https://{Files}/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += OnFileRequested;
        core.WebMessageReceived += OnMessage;
        core.ContextMenuRequested += (_, e) => { if (!e.ContextMenuTarget.IsEditable && !e.ContextMenuTarget.HasSelection) e.Handled = true; };
        core.NewWindowRequested += (_, e) => { e.Handled = true; Browse(e.Uri); };
        core.NavigationStarting += (_, e) => { if (!Ours(e.Uri)) { e.Cancel = true; Browse(e.Uri); } };
        core.PermissionRequested += (_, e) => e.State = e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
        core.ProcessFailed += (_, e) => { if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited) core.Reload(); };
        core.Navigate($"https://{Site}/app/index.html");
    }

    private static bool Ours(string uri) => Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host == Site;
    private static void Browse(string uri) { if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == "https") Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); }

    private void Post(string message) { if (_web.CoreWebView2 is { } core) core.PostWebMessageAsString(message); }

    private async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!Ours(e.Source)) return;
        var message = e.TryGetWebMessageAsString();
        var files = e.AdditionalObjects is { Count: > 0 } objects ? objects.Select(o => (o as CoreWebView2File)?.Path is { Length: > 0 } p ? p : null).ToList() : null;
        Post(await _host.Handle(message, files));
    }

    // Lets the page's own converters read a file the person handed over. The host decides which files count.
    private void OnFileRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var env = _web.CoreWebView2.Environment;
        var path = Uri.UnescapeDataString(new Uri(e.Request.Uri).AbsolutePath.TrimStart('/'));
        try
        {
            if (_host.MayRead(path))
            {
                var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                e.Response = env.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: application/octet-stream\nContent-Length: {stream.Length}\nAccess-Control-Allow-Origin: https://{Site}");
                return;
            }
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", $"Access-Control-Allow-Origin: https://{Site}");
    }

    public void Bring()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Native.SetForegroundWindow(_hwnd);
        _web.Focus();
    }

    /// <summary>Turns Ctrl+Shift+Space on or off. False when another app already has it.</summary>
    public bool Hotkey(bool on)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        Native.UnregisterHotKey(hwnd, 1);
        return !on || Native.RegisterHotKey(hwnd, 1, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, Native.VK_SPACE);
    }

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        switch (msg)
        {
            // Give the title bar's space to the page; the sides and the bottom keep their invisible resize borders.
            case Native.WM_NCCALCSIZE when w != 0:
            {
                var before = Marshal.PtrToStructure<Native.RECT>(l);
                Native.DefWindowProc(hwnd, msg, w, l);
                var after = Marshal.PtrToStructure<Native.RECT>(l);
                after.Top = before.Top;
                if (WindowState == WindowState.Maximized || (Native.GetWindowLongPtr(hwnd, -16) & 0x01000000) != 0)
                {
                    var dpi = Native.GetDpiForWindow(hwnd);
                    after.Top += Native.GetSystemMetricsForDpi(Native.SM_CYSIZEFRAME, dpi) + Native.GetSystemMetricsForDpi(Native.SM_CXPADDEDBORDER, dpi);
                }
                Marshal.StructureToPtr(after, l, false);
                handled = true;
                return 0;
            }
            case Native.WM_NCHITTEST when WindowState != WindowState.Maximized:
            {
                var p = PointFromScreen(new Point((short)(l & 0xffff), (short)((l >> 16) & 0xffff)));
                if (p.Y is >= 0 and < 3 && p.X >= 0 && p.X <= ActualWidth) { handled = true; return p.X < 10 ? 13 : p.X > ActualWidth - 26 ? 14 : 12; }
                break;
            }
            case Native.WM_HOTKEY: HotkeyPressed?.Invoke(); handled = true; break;
        }
        return 0;
    }
}
