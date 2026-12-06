using System.Diagnostics;
using System.IO.Pipes;
using Avalonia;
using Avalonia.Threading;
using Avalonia.Media;
using HaloConvert.Services;

namespace HaloConvert.Desktop;

internal static class Program
{
    private static readonly string PipeName = "HaloConvert-" + Environment.UserName;

    [STAThread]
    public static void Main(string[] args)
    {
        var files = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).Select(Path.GetFullPath).ToList();

        // One window: a second launch hands its files to the first and quits.
        using var mutex = new Mutex(true, "HaloConvert.SingleInstance." + Environment.UserName, out var first);
        if (!first && Forward(files)) return;

        App.Platform = new DesktopPlatform();
        App.StartupFiles = files;
        if (first) _ = Task.Run(ListenAsync);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static bool Forward(IReadOnlyList<string> files)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            pipe.Connect(1500);
            using var writer = new StreamWriter(pipe);
            writer.Write(string.Join('\n', files));
            return true;
        }
        catch (Exception e) when (e is TimeoutException or IOException) { return false; }
    }

    private static async Task ListenAsync()
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe);
                var files = (await reader.ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
                Dispatcher.UIThread.Post(() => App.Open(files));
            }
            catch (IOException) { await Task.Delay(200); }
        }
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .WithInterFont()
        .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
        .LogToTrace();
}

/// <summary>Windows (and, for development, Linux and macOS) behaviour.</summary>
public sealed class DesktopPlatform : IPlatform
{
    public string DeviceNoun => OperatingSystem.IsMacOS() ? "Mac" : "PC";
    public bool SupportsEngines => true;

    public string? Downloads => Existing(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
    public string? Desktop => Existing(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));

    private static string? Existing(string path) => Directory.Exists(path) ? path : null;

    public void Reveal(string path)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { File.Exists(path) ? $"/select,{path}" : path } });
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", ["-R", path]);
            else
                Process.Start("xdg-open", [Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? path]);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    public void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}
