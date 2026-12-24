using System.Collections.Concurrent;
using System.Text.Json;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using Java.Interop;
using Recast.Host;
using Uri = Android.Net.Uri;
using Path = System.IO.Path;

namespace Recast.Droid;

/// <summary>The one screen: a web view with the interface, on the same host as the Windows app. Also takes files shared from other apps.</summary>
[Activity(Name = "com.recast.converter.MainActivity", Label = "Recast", MainLauncher = true, LaunchMode = LaunchMode.SingleTask, Exported = true, WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Density)]
[IntentFilter([Intent.ActionSend, Intent.ActionSendMultiple], Categories = [Intent.CategoryDefault], DataMimeType = "*/*")]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataSchemes = ["content"], DataMimeType = "*/*")]
public sealed class MainActivity : Activity, View.IOnApplyWindowInsetsListener
{
    private const int PickCode = 1;
    private RecastHost _host = null!;
    private WebView _web = null!;
    private FrameLayout _root = null!;
    private TaskCompletionSource<IReadOnlyList<string>>? _picking;

    protected override void OnCreate(Bundle? saved)
    {
        base.OnCreate(saved);
        ClearOpened();
        _night = IsNight(Resources?.Configuration);
        _host = new RecastHost(new AndroidShell(this), Path.Combine(FilesDir!.AbsolutePath, "data"));
        _host.Send += Post;

        // Page tools only reach phones whose owner turned on USB debugging, and only from a computer they approved.
        WebView.SetWebContentsDebuggingEnabled(Settings.Global.GetInt(ContentResolver, Settings.Global.AdbEnabled, 0) == 1);
        _web = new WebView(this) { OverScrollMode = OverScrollMode.Never };
        _web.SetBackgroundColor(Color.Transparent);
        var s = _web.Settings;
        s.JavaScriptEnabled = true;
        s.DomStorageEnabled = true;
        s.AllowFileAccess = false;
        s.AllowContentAccess = false;
        s.TextZoom = 100;
        _web.SetWebViewClient(new Pages(this, () => _host));
        _web.AddJavascriptInterface(new Bridge(m => _ = Answer(m), () => _night), "RecastAndroid");
        _root = new FrameLayout(this);
        _root.AddView(_web, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        _root.SetOnApplyWindowInsetsListener(this);
        SetContentView(_root);

        if (Build.VERSION.SdkInt <= BuildVersionCodes.Q && CheckSelfPermission(global::Android.Manifest.Permission.WriteExternalStorage) != Permission.Granted)
            RequestPermissions([global::Android.Manifest.Permission.WriteExternalStorage], 2);

        _web.LoadUrl(Pages.Start);
        if (saved is null) Take(Intent);
    }

    // The activity stays alive when the phone switches between light and dark, so the page is told.
    private volatile bool _night;
    private static bool IsNight(global::Android.Content.Res.Configuration? c) => c is not null && (c.UiMode & global::Android.Content.Res.UiMode.NightMask) == global::Android.Content.Res.UiMode.NightYes;
    public override void OnConfigurationChanged(global::Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        _night = IsNight(newConfig);
        _web.EvaluateJavascript("window.recastNight&&recastNight()", null);
    }

    protected override void OnNewIntent(Intent? intent) { base.OnNewIntent(intent); Take(intent); }

    protected override void OnDestroy()
    {
        _picking?.TrySetResult([]);
        _root.RemoveView(_web);
        _web.Destroy();
        _ = _host.DisposeAsync();
        base.OnDestroy();
    }

    /* ---------- the page ---------- */

    private async Task Answer(string message) => Post(await Task.Run(() => _host.Handle(message)));
    private void Post(string message) => RunOnUiThread(() => { if (!IsDestroyed) _web.EvaluateJavascript($"window.recastReceive&&recastReceive({JsonSerializer.Serialize(message)})", null); });

    private sealed class Bridge(Action<string> got, Func<bool> night) : Java.Lang.Object
    {
        [JavascriptInterface, Export("post")]
        public void Post(string message) => got(message);

        [JavascriptInterface, Export("night")]
        public bool Night() => night();
    }

    // Keep the page clear of the status bar, the camera, the navigation bar and the keyboard.
    public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            var i = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout() | WindowInsets.Type.Ime());
            v.SetPadding(i.Left, i.Top, i.Right, i.Bottom);
            return WindowInsets.Consumed;
        }
#pragma warning disable CA1422
        v.SetPadding(insets.SystemWindowInsetLeft, insets.SystemWindowInsetTop, insets.SystemWindowInsetRight, insets.SystemWindowInsetBottom);
        return insets.ConsumeSystemWindowInsets()!;
#pragma warning restore CA1422
    }

    public void Paint(string look, string mode) => RunOnUiThread(() =>
    {
        var dark = mode == "dark";
        var canvas = Color.ParseColor((look, dark) switch { ("liquid", true) => "#07080d", ("liquid", _) => "#f3f0e8", (_, true) => "#0c0716", _ => "#eeedf3" });
        _root.SetBackgroundColor(canvas);
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            const int bars = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
            Window!.InsetsController?.SetSystemBarsAppearance(dark ? 0 : bars, bars);
        }
#pragma warning disable CA1422, CS0618
        else Window!.DecorView.SystemUiFlags = dark ? 0 : SystemUiFlags.LightStatusBar | SystemUiFlags.LightNavigationBar;
#pragma warning restore CA1422, CS0618
    });

    // Back closes what is open, then goes to the page before, then leaves the app running.
#pragma warning disable CS0672, CA1422
    public override void OnBackPressed() => _web.EvaluateJavascript("(()=>{if(!document.querySelector('[role=dialog],[role=menu]'))return false;(document.activeElement||document.body).dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}));return true})()",
        new Result(closed => { if (closed == "true") return; if (_web.CanGoBack()) _web.GoBack(); else MoveTaskToBack(true); }));
#pragma warning restore CS0672, CA1422

    private sealed class Result(Action<string?> done) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => done(value?.ToString());
    }

    /* ---------- files ---------- */

    private string Opened => Path.Combine(CacheDir!.AbsolutePath, "opened");

    private void ClearOpened()
    {
        try { if (Directory.Exists(Opened)) foreach (var d in Directory.GetDirectories(Opened)) if (Directory.GetLastWriteTimeUtc(d) < DateTime.UtcNow.AddDays(-1)) Directory.Delete(d, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public Task<IReadOnlyList<string>> Pick(IReadOnlyList<string> extensions)
    {
        _picking?.TrySetResult([]);
        _picking = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var intent = new Intent(Intent.ActionOpenDocument).AddCategory(Intent.CategoryOpenable)!.SetType("*/*")!.PutExtra(Intent.ExtraAllowMultiple, true)!;
        var types = extensions.Select(e => MimeTypeMap.Singleton?.GetMimeTypeFromExtension(e)).ToList();
        // Only narrow the list when Android knows every type; otherwise files would be greyed out for no reason.
        if (types.Count > 0 && types.All(t => t is not null)) intent.PutExtra(Intent.ExtraMimeTypes, types.Distinct().ToArray()!);
        RunOnUiThread(() =>
        {
            try { StartActivityForResult(intent, PickCode); }
            catch (ActivityNotFoundException) { _picking.TrySetResult([]); }
        });
        return _picking.Task;
    }

    protected override void OnActivityResult(int code, Android.App.Result result, Intent? data)
    {
        base.OnActivityResult(code, result, data);
        if (code != PickCode || _picking is not { } picking) return;
        var uris = result == Android.App.Result.Ok ? Uris(data) : [];
        _ = Task.Run(() => picking.TrySetResult(CopyIn(uris)));
    }

    private void Take(Intent? intent)
    {
        if (intent?.Action is not (Intent.ActionSend or Intent.ActionSendMultiple or Intent.ActionView)) return;
        var uris = Uris(intent);
        if (uris.Count == 0) return;
        _ = Task.Run(() =>
        {
            var files = CopyIn(uris);
            if (files.Count > 0) _host.Incoming(files);
            else RunOnUiThread(() => Toast.MakeText(this, "Recast couldn't open that file.", ToastLength.Long)!.Show());
        });
    }

    private static List<Uri> Uris(Intent? intent)
    {
        var uris = new List<Uri>();
        if (intent is null) return uris;
#pragma warning disable CA1422
        if (intent.Action == Intent.ActionSend && intent.GetParcelableExtra(Intent.ExtraStream) is Uri one) uris.Add(one);
        if (intent.Action == Intent.ActionSendMultiple && intent.GetParcelableArrayListExtra(Intent.ExtraStream) is { } many) uris.AddRange(many.OfType<Uri>());
#pragma warning restore CA1422
        if (uris.Count == 0 && intent.ClipData is { } clip)
            for (var i = 0; i < clip.ItemCount; i++) if (clip.GetItemAt(i)?.Uri is { } u) uris.Add(u);
        if (uris.Count == 0 && intent.Data is { } data) uris.Add(data);
        // Only other apps' shared content, never paths: a path could point at this app's own files.
        return uris.Where(u => u.Scheme == ContentResolver.SchemeContent && u.Authority != AndroidShell.Authority).ToList();
    }

    // Shared content has no path, so it is copied into the app's cache. Each file keeps its own name.
    private List<string> CopyIn(IReadOnlyList<Uri> uris)
    {
        var paths = new List<string>();
        foreach (var uri in uris)
        {
            try
            {
                var folder = Path.Combine(Opened, Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(folder);
                using var input = ContentResolver!.OpenInputStream(uri);
                if (input is null) continue;
                var path = Path.Combine(folder, NameOf(uri));
                using (var output = File.Create(path)) input.CopyTo(output);
                paths.Add(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Java.Lang.Exception) { }
        }
        return paths;
    }

    private string NameOf(Uri uri)
    {
        string? name = null;
        try
        {
            using var cursor = ContentResolver!.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
            if (cursor?.MoveToFirst() == true) name = cursor.GetString(0);
        }
        catch (Java.Lang.Exception) { }
        name = Path.GetFileName((name ?? uri.LastPathSegment ?? "").Replace('\\', '/').Trim());
        if (name is "" or "." or "..") name = "file";
        if (!Path.HasExtension(name) && MimeTypeMap.Singleton?.GetExtensionFromMimeType(ContentResolver!.GetType(uri)) is { } e) name += "." + e;
        return name;
    }
}

/// <summary>Serves the interface from the app package, and files the person handed over. Everything else opens in the browser.</summary>
internal sealed class Pages(Activity activity, Func<RecastHost> host) : WebViewClient
{
    private const string Origin = "recast.example", FilePrefix = "/~file/";
    public const string Start = $"https://{Origin}/app/index.html";

    public override WebResourceResponse? ShouldInterceptRequest(WebView? view, IWebResourceRequest? request)
    {
        var url = request?.Url;
        if (url is null || url.Host != Origin) return null;
        var path = url.Path ?? "/"; // decoded by Android
        try
        {
            if (path.StartsWith(FilePrefix, StringComparison.Ordinal))
            {
                var file = path[FilePrefix.Length..];
                return host().MayRead(file) ? Reply("application/octet-stream", File.OpenRead(file)) : Missing();
            }
            var asset = "web" + (path.EndsWith('/') ? path + "index.html" : path);
            // Android wants the bare type here; "; charset" would turn the page into plain text.
            return Reply(Mime.Of(asset).Split(';')[0], Asset(asset));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Java.IO.IOException) { return Missing(); }
    }

    // The packager may unpack ".gz" files and drop the ending.
    private Stream Asset(string name)
    {
        try { return activity.Assets!.Open(name); }
        catch (Java.IO.IOException) when (name.EndsWith(".gz", StringComparison.Ordinal)) { return activity.Assets!.Open(name[..^3]); }
    }

    private static readonly Dictionary<string, string> Headers = new() { ["Cache-Control"] = "no-store" };
    private static WebResourceResponse Reply(string type, Stream body) => new(type, type.StartsWith("text/", StringComparison.Ordinal) || type.Contains("javascript") ? "utf-8" : null, 200, "OK", Headers, body);
    private static WebResourceResponse Missing() => new("text/plain", "utf-8", 404, "Not Found", Headers, new MemoryStream());

    public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
    {
        if (request?.Url is not { } url || url.Host == Origin) return false;
        if (url.Scheme == "https") try { activity.StartActivity(new Intent(Intent.ActionView, url)); } catch (ActivityNotFoundException) { }
        return true;
    }
}
