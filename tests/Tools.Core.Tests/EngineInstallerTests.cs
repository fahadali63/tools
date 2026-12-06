using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class EngineInstallerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-engines-store").FullName;
    public void Dispose() => Temp.Delete(_dir);

    private sealed class Serve(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    private static byte[] Zip(params (string Name, string Text)[] files)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in files)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(text);
            }
        return ms.ToArray();
    }

    private static EngineEntry Entry(byte[] zip, string? sha = null) => new()
    {
        Id = "ffmpeg", Name = "FFmpeg", Version = "1.0",
        Downloads = { ["test"] = new EngineDownload
        {
            Url = "https://example.test/ffmpeg.zip",
            Sha256 = sha ?? Convert.ToHexString(SHA256.HashData(zip)),
            Executable = "bin/ffmpeg.exe",
        } },
    };

    private (EngineInstaller Installer, EngineStore Store) Make(byte[] served)
    {
        var store = new EngineStore(Path.Combine(_dir, "engines"));
        return (new EngineInstaller(new HttpClient(new Serve(served)), store), store);
    }

    [Fact]
    public async Task Runs_an_installer_into_the_engine_folder()
    {
        var body = new byte[] { 1, 2, 3 };
        var (installer, store) = Make(body);
        var entry = new EngineEntry
        {
            Id = "tesseract", Name = "Tesseract", Version = "5",
            Downloads = { ["test"] = new EngineDownload
            {
                Url = "https://example.test/setup.exe", Kind = "exe", Arguments = "/S /D={dir}",
                Sha256 = Convert.ToHexString(SHA256.HashData(body)), Executable = "tesseract.exe",
            } },
        };
        if (!OperatingSystem.IsWindows())
        {
            await Assert.ThrowsAsync<EngineInstallException>(() => installer.InstallAsync(entry, "test"));
            return;
        }
        System.Diagnostics.ProcessStartInfo? ran = null;
        installer.RunProcess = (info, _) =>
        {
            ran = info;
            var dir = info.Arguments.Split("/D=")[1];
            File.WriteAllText(Path.Combine(dir, "tesseract.exe"), "fake");
            return Task.FromResult(0);
        };
        await installer.InstallAsync(entry, "test");
        Assert.NotNull(ran);
        Assert.EndsWith(".exe", ran!.FileName);
        Assert.Contains(store.FolderOf("tesseract"), ran.Arguments);
        Assert.True(store.IsInstalled("tesseract"));

        // A failing installer leaves nothing behind.
        installer.RunProcess = (_, _) => Task.FromResult(1603);
        await Assert.ThrowsAsync<EngineInstallException>(() => installer.InstallAsync(entry, "test"));
        Assert.False(store.IsInstalled("tesseract"));
    }

    [Fact]
    public async Task Records_an_installer_that_picks_its_own_folder()
    {
        if (!OperatingSystem.IsWindows()) return;
        var body = new byte[] { 4, 5, 6 };
        var (installer, store) = Make(body);
        var own = Path.Combine(Path.GetTempPath(), "own-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("HALO_TEST_OWN", own);
        var entry = new EngineEntry
        {
            Id = "tesseract", Name = "Tesseract", Version = "5",
            Downloads = { ["test"] = new EngineDownload
            {
                Url = "https://example.test/setup.exe", Kind = "exe", Arguments = "/S",
                Sha256 = Convert.ToHexString(SHA256.HashData(body)), Executable = "tesseract.exe",
                InstallsTo = ["%HALO_TEST_MISSING%\\nowhere", "%HALO_TEST_OWN%"],
            } },
        };
        installer.RunProcess = (_, _) =>
        {
            Directory.CreateDirectory(own);
            File.WriteAllText(Path.Combine(own, "tesseract.exe"), "fake");
            return Task.FromResult(0);
        };
        try
        {
            await installer.InstallAsync(entry, "test");
            Assert.Equal(Path.Combine(own, "tesseract.exe"), store.ExecutablePath("tesseract"));
            Assert.Equal(own, store.LocationOf("tesseract"));
        }
        finally { Directory.Delete(own, true); }
    }

    [Fact]
    public async Task Installs_a_verified_engine_and_the_store_finds_it()
    {
        var zip = Zip(("bin/ffmpeg.exe", "fake"));
        var (installer, store) = Make(zip);
        await installer.InstallAsync(Entry(zip), "test");

        Assert.True(store.IsInstalled("ffmpeg"));
        Assert.Equal("1.0", store.InstalledVersion("ffmpeg"));
        Assert.True(File.Exists(store.ExecutablePath("ffmpeg")));

        store.Remove("ffmpeg");
        Assert.False(store.IsInstalled("ffmpeg"));
    }

    [Fact]
    public async Task A_wrong_checksum_installs_nothing()
    {
        var zip = Zip(("bin/ffmpeg.exe", "fake"));
        var (installer, store) = Make(zip);
        var ex = await Assert.ThrowsAsync<EngineInstallException>(() => installer.InstallAsync(Entry(zip, new string('0', 64)), "test"));
        Assert.Contains("checksum", ex.Message);
        Assert.False(store.IsInstalled("ffmpeg"));
        Assert.Empty(Directory.GetFileSystemEntries(store.Root));
    }

    [Fact]
    public async Task An_entry_without_a_checksum_is_refused()
    {
        var zip = Zip(("bin/ffmpeg.exe", "fake"));
        var (installer, _) = Make(zip);
        var entry = Entry(zip, "");
        await Assert.ThrowsAsync<EngineInstallException>(() => installer.InstallAsync(entry, "test"));
    }

    [Fact]
    public async Task Paths_that_escape_the_folder_are_refused()
    {
        var zip = Zip(("bin/ffmpeg.exe", "fake"), ("../evil.txt", "x"));
        var (installer, store) = Make(zip);
        await Assert.ThrowsAsync<EngineInstallException>(() => installer.InstallAsync(Entry(zip), "test"));
        Assert.False(File.Exists(Path.Combine(store.Root, "evil.txt")));
        Assert.False(store.IsInstalled("ffmpeg"));
    }

    [Fact]
    public async Task A_missing_platform_is_reported()
    {
        var zip = Zip(("bin/ffmpeg.exe", "fake"));
        var (installer, _) = Make(zip);
        await Assert.ThrowsAsync<EngineInstallException>(() => installer.InstallAsync(Entry(zip), "other-platform"));
    }

    [Fact]
    public void Ffmpeg_is_unavailable_until_installed_and_then_joins_the_routes()
    {
        var store = new EngineStore(Path.Combine(_dir, "engines"));
        Assert.Null(new RoutePlanner(EngineRegistry.CreateAll(store)).Plan("mp4", "mp3"));

        Directory.CreateDirectory(store.FolderOf("ffmpeg") + "/bin");
        File.WriteAllText(store.FolderOf("ffmpeg") + "/bin/ffmpeg.exe", "fake");
        File.WriteAllText(store.FolderOf("ffmpeg") + "/installed.json", """{"Version":"1","Executable":"bin/ffmpeg.exe"}""");
        Assert.NotNull(new RoutePlanner(EngineRegistry.CreateAll(store)).Plan("mp4", "mp3"));
    }
}
