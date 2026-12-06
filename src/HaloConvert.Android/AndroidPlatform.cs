using Android.Content;
using Android.Webkit;
using AndroidX.Core.Content;
using HaloConvert.Services;
using AEnvironment = Android.OS.Environment;

namespace HaloConvert.Android;

/// <summary>Android behaviour: results go to Downloads › HaloConvert; "Show" shares a file, "Open" views it.</summary>
public sealed class AndroidPlatform(Context context) : IPlatform
{
    private const string Authority = "com.halo.convert.files";
    private string? _output;

    public string DeviceNoun => "phone";
    public bool SupportsEngines => false;
    public string? Downloads => DefaultOutput;
    public string? Desktop => null;

    public string? DefaultOutput => _output ??= FindOutput();

    // The shared Downloads folder when the app may write there, otherwise the app's own visible folder.
    private string FindOutput()
    {
#pragma warning disable CA1422
        var shared = AEnvironment.GetExternalStoragePublicDirectory(AEnvironment.DirectoryDownloads)?.AbsolutePath;
#pragma warning restore CA1422
        if (shared != null && CanWrite(Path.Combine(shared, "HaloConvert"))) return Path.Combine(shared, "HaloConvert");
        var own = Path.Combine(context.GetExternalFilesDir(null)?.AbsolutePath ?? context.FilesDir!.AbsolutePath, "HaloConvert");
        Directory.CreateDirectory(own);
        return own;
    }

    private static bool CanWrite(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, ".halo-probe");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public void Reveal(string path) => Start(path, Intent.ActionSend, "Save or share");

    public void Open(string path)
    {
        if (Directory.Exists(path)) { Reveal(path); return; }
        Start(path, Intent.ActionView, "Open with");
    }

    private void Start(string path, string action, string title)
    {
        if (!File.Exists(path)) return;
        try
        {
            var uri = FileProvider.GetUriForFile(context, Authority, new Java.IO.File(path));
            var type = MimeTypeMap.Singleton?.GetMimeTypeFromExtension(Path.GetExtension(path).TrimStart('.').ToLowerInvariant()) ?? "*/*";
            var intent = new Intent(action);
            if (action == Intent.ActionSend) { intent.SetType(type); intent.PutExtra(Intent.ExtraStream, uri); }
            else intent.SetDataAndType(uri, type);
            intent.AddFlags(ActivityFlags.GrantReadUriPermission);
            var chooser = Intent.CreateChooser(intent, title)!;
            chooser.AddFlags(ActivityFlags.NewTask);
            context.StartActivity(chooser);
        }
        catch (Exception e) when (e is Java.Lang.IllegalArgumentException or ActivityNotFoundException) { }
    }
}
