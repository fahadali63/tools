using SkiaSharp;
using Tools.Core.Presets;
using Tools.Core.Watching;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class WatchAndHostTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-watch").FullName;
    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public async Task A_file_dropped_into_a_watched_folder_is_converted_once()
    {
        await using var host = ToolsHost.Create(Path.Combine(_dir, "data"));
        var inbox = Directory.CreateDirectory(Path.Combine(_dir, "inbox")).FullName;
        using var watcher = new FolderWatcher(new WatchRule { Folder = inbox }, new Preset { TargetFormat = "jpg" }, host.Queue, TimeSpan.FromMilliseconds(200));
        var jobs = 0;
        watcher.JobStarted += _ => Interlocked.Increment(ref jobs);
        watcher.Start();

        using (var bmp = new SKBitmap(10, 10))
        {
            bmp.Erase(SKColors.Purple);
            using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
            var temp = Path.Combine(_dir, "pic.png");
            File.WriteAllBytes(temp, data.ToArray());
            File.Move(temp, Path.Combine(inbox, "pic.png"));
        }

        var expected = Path.Combine(inbox, "pic.jpg");
        for (var i = 0; i < 100 && !File.Exists(expected); i++)
            await Task.Delay(200);
        Assert.True(File.Exists(expected));

        await Task.Delay(1500); // the result must not come round again
        Assert.Equal(1, jobs);
        Assert.False(File.Exists(Path.Combine(inbox, "pic (2).jpg")));
    }

    [Fact]
    public async Task Host_uses_its_own_data_folder_and_picks_up_installed_engines()
    {
        await using var host = ToolsHost.Create(Path.Combine(_dir, "data2"));
        Assert.Null(host.Planner.Plan("mp4", "mp3"));
        Assert.NotEmpty(host.Manifest.Engines);

        var folder = host.Engines.FolderOf("ffmpeg");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "ffmpeg.exe"), "fake");
        File.WriteAllText(Path.Combine(folder, "installed.json"), """{"Version":"1","Executable":"ffmpeg.exe"}""");
        host.Reload();
        Assert.NotNull(host.Planner.Plan("mp4", "mp3"));
        Assert.Same(host.Service, host.Queue.Service);
    }
}
