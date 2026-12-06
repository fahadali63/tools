using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using Avalonia.Media;
using Avalonia.Threading;
using HaloConvert.Services;

namespace HaloConvert.Android;

[Application]
public sealed class AndroidApp : AvaloniaAndroidApplication<App>
{
    public AndroidApp(IntPtr javaReference, JniHandleOwnership transfer) : base(javaReference, transfer) { }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        App.Platform = new AndroidPlatform(this);
        Files.ImportFolder = Path.Combine(CacheDir!.AbsolutePath, "imported");
        return base.CustomizeAppBuilder(builder)
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });
    }
}

/// <summary>The one screen. Also receives files shared from other apps ("Share › HaloConvert").</summary>
[Activity(Label = "HaloConvert", Theme = "@style/HaloTheme", Icon = "@drawable/icon", MainLauncher = true,
    LaunchMode = LaunchMode.SingleTask, Exported = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
[IntentFilter([Intent.ActionSend, Intent.ActionSendMultiple], Categories = [Intent.CategoryDefault], DataMimeType = "*/*")]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataMimeType = "*/*")]
public sealed class MainActivity : AvaloniaMainActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Files shared before start-up are opened once the interface exists.
        if (savedInstanceState is null) App.StartupFiles = Received(Intent);
        base.OnCreate(savedInstanceState);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        var files = Received(intent);
        if (files.Count > 0) Dispatcher.UIThread.Post(() => App.Open(files));
    }

    // Copies shared content into the app's import folder, because content links have no file path.
    private List<string> Received(Intent? intent)
    {
        var uris = new List<global::Android.Net.Uri>();
        switch (intent?.Action)
        {
            case Intent.ActionSend when Extra(intent) is { } one: uris.Add(one); break;
            case Intent.ActionSendMultiple:
                if (Extras(intent) is { } many) uris.AddRange(many);
                break;
            case Intent.ActionView when intent.Data is { } data: uris.Add(data); break;
        }
        if (uris.Count == 0 && intent?.ClipData is { } clip)
            for (var i = 0; i < clip.ItemCount; i++)
                if (clip.GetItemAt(i)?.Uri is { } u) uris.Add(u);

        var paths = new List<string>();
        Directory.CreateDirectory(Files.ImportFolder);
        foreach (var uri in uris)
        {
            try
            {
                var target = Unique(Path.Combine(Files.ImportFolder, NameOf(uri)));
                using var input = ContentResolver!.OpenInputStream(uri);
                if (input is null) continue;
                using var output = File.Create(target);
                input.CopyTo(output);
                paths.Add(target);
            }
            catch (Exception e) when (e is IOException or Java.Lang.SecurityException or Java.IO.FileNotFoundException) { }
        }
        return paths;
    }

    private static global::Android.Net.Uri? Extra(Intent intent) =>
        Build.VERSION.SdkInt >= BuildVersionCodes.Tiramisu
            ? intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(global::Android.Net.Uri))) as global::Android.Net.Uri
#pragma warning disable CA1422
            : intent.GetParcelableExtra(Intent.ExtraStream) as global::Android.Net.Uri;
#pragma warning restore CA1422

    private static IEnumerable<global::Android.Net.Uri>? Extras(Intent intent) =>
#pragma warning disable CA1422
        intent.GetParcelableArrayListExtra(Intent.ExtraStream)?.OfType<global::Android.Net.Uri>();
#pragma warning restore CA1422

    private string NameOf(global::Android.Net.Uri uri)
    {
        string? name = null;
        try
        {
            using var cursor = ContentResolver!.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
            if (cursor != null && cursor.MoveToFirst()) name = cursor.GetString(0);
        }
        catch (Java.Lang.Exception) { }
        name ??= uri.LastPathSegment ?? "shared-file";
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    private static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 2; ; i++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(candidate)) return candidate;
        }
    }
}
