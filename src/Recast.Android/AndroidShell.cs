using Android.App;
using Android.Content;
using Android.Media;
using Android.Webkit;
using AndroidX.Core.Content;
using Recast.Host;
using AEnvironment = Android.OS.Environment;
using Path = System.IO.Path;

namespace Recast.Droid;

/// <summary>Android's part of the host: results go to Downloads › Recast, and files are opened and shared with other apps.</summary>
internal sealed class AndroidShell(MainActivity activity) : IShell
{
    public const string Authority = "com.recast.converter.files";
    private string? _shared;

    public string Platform => "android";
    public string Version => activity.PackageManager!.GetPackageInfo(activity.PackageName!, 0)?.VersionName ?? "";
    public string? UserName => null;
    public bool CanSaveBeside => false;
    public IReadOnlyList<string> UsualFolders => [];

    // The shared Downloads folder when the app may write there, otherwise the app's own folder.
    public string DefaultOutput
    {
        get
        {
            if (_shared is not null) return _shared;
#pragma warning disable CA1422
            var downloads = AEnvironment.GetExternalStoragePublicDirectory(AEnvironment.DirectoryDownloads)!.AbsolutePath;
#pragma warning restore CA1422
            var folder = Path.Combine(downloads, "Recast");
            if (CanWrite(folder)) return _shared = folder;
            var own = Path.Combine(activity.GetExternalFilesDir(null)?.AbsolutePath ?? activity.FilesDir!.AbsolutePath, "Recast");
            Directory.CreateDirectory(own);
            return own;
        }
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $"probe-{Guid.NewGuid():N}.txt");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public Task<IReadOnlyList<string>> PickFiles(IReadOnlyList<string> extensions) => activity.Pick(extensions);
    public Task<string?> PickFolder() => Task.FromResult<string?>(null);

    public Task<string?> PickSave(string name)
    {
        var folder = DefaultOutput;
        var path = Path.Combine(folder, name);
        for (var i = 2; File.Exists(path); i++) path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({i}){Path.GetExtension(name)}");
        return Task.FromResult<string?>(path);
    }

    private static string TypeOf(string path) => MimeTypeMap.Singleton?.GetMimeTypeFromExtension(Path.GetExtension(path).TrimStart('.').ToLowerInvariant()) ?? "*/*";
    private global::Android.Net.Uri Link(string path) => FileProvider.GetUriForFile(activity, Authority, new Java.IO.File(path))!;

    public void Reveal(string path) => Share([path]);

    public void Open(string path)
    {
        var intent = new Intent(Intent.ActionView).SetDataAndType(Link(path), TypeOf(path))!.AddFlags(ActivityFlags.GrantReadUriPermission)!;
        activity.RunOnUiThread(() =>
        {
            try { activity.StartActivity(intent); }
            catch (ActivityNotFoundException) { Share([path]); } // nothing here opens this format
        });
    }

    public void Share(IReadOnlyList<string> paths)
    {
        var links = paths.Select(Link).ToList();
        var intent = new Intent(links.Count > 1 ? Intent.ActionSendMultiple : Intent.ActionSend);
        intent.SetType(paths.Select(TypeOf).Distinct().Count() == 1 ? TypeOf(paths[0]) : "*/*");
        if (links.Count > 1) intent.PutParcelableArrayListExtra(Intent.ExtraStream, links.Cast<Android.OS.IParcelable>().ToList());
        else intent.PutExtra(Intent.ExtraStream, links[0]);
        intent.ClipData = ClipData.NewRawUri("", links[0]);
        foreach (var l in links.Skip(1)) intent.ClipData!.AddItem(new ClipData.Item(l));
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        activity.RunOnUiThread(() => activity.StartActivity(Intent.CreateChooser(intent, (string?)null)));
    }

    public void Written(IReadOnlyList<string> paths) => MediaScannerConnection.ScanFile(activity, [.. paths], null, null);

    public void Window(string action) { }
    public void Theme(string look, string mode) => activity.Paint(look, mode);
    public bool GetSwitch(string key) => false;
    public void SetSwitch(string key, bool on) { }
}
