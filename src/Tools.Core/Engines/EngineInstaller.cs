using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Tools.Core.Engines;

public sealed class EngineInstallException(string message) : Exception(message);

/// <summary>
/// Downloads an optional engine only when the user asks for it, checks its SHA-256, unpacks it safely and records it.
/// The app contacts the download address only during an install; nothing else leaves the device.
/// </summary>
public sealed class EngineInstaller(HttpClient http, EngineStore store)
{
    /// <summary>An engine can't unpack to more than this many bytes (a guard against decompression bombs).</summary>
    public long MaxUnpackedBytes { get; set; } = 4L * 1024 * 1024 * 1024;

    /// <summary>Runs an installer program and returns its exit code. Replaceable in tests.</summary>
    public Func<ProcessStartInfo, CancellationToken, Task<int>> RunProcess { get; set; } = DefaultRunAsync;

    /// <summary>True when this device can run installers of <paramref name="kind"/>.</summary>
    public static bool CanInstall(string kind) => kind == "zip" || (OperatingSystem.IsWindows() && kind is "msi" or "exe");

    public async Task InstallAsync(EngineEntry entry, string platform, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!entry.Downloads.TryGetValue(platform, out var download))
            throw new EngineInstallException($"{entry.Name} isn't available for {platform}.");
        if (string.IsNullOrWhiteSpace(download.Sha256))
            throw new EngineInstallException($"{entry.Name} has no checksum in the manifest, so it can't be installed safely.");
        if (!Uri.TryCreate(download.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new EngineInstallException($"{entry.Name} has no secure (https) download address.");

        Directory.CreateDirectory(store.Root);
        var temp = Path.Combine(store.Root, $"{entry.Id}.{Guid.NewGuid():N}.download");
        var staging = Path.Combine(store.Root, $"{entry.Id}.installing");
        try
        {
            var kind = string.IsNullOrWhiteSpace(download.Kind) ? "zip" : download.Kind.Trim().ToLowerInvariant();
            if (!CanInstall(kind))
                throw new EngineInstallException($"{entry.Name} comes as an {kind.ToUpperInvariant()} installer, which only runs on Windows.");
            await DownloadAsync(uri, temp, download.SizeBytes, progress, cancellationToken);
            await VerifyAsync(temp, download.Sha256, cancellationToken);

            if (kind != "zip")
            {
                await RunInstallerAsync(entry, download, kind, temp, cancellationToken);
                progress?.Report(1);
                return;
            }

            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Unpack(temp, staging);
            if (!File.Exists(Path.Combine(staging, download.Executable)))
                throw new EngineInstallException($"{entry.Name} didn't contain {download.Executable}.");

            var final = store.FolderOf(entry.Id);
            if (Directory.Exists(final)) Directory.Delete(final, true);
            Directory.Move(staging, final);
            store.WriteMarker(entry.Id, entry.Version, download.Executable);
            progress?.Report(1);
        }
        finally
        {
            TryDelete(temp);
            if (Directory.Exists(staging))
                try { Directory.Delete(staging, true); } catch (IOException) { }
        }
    }

    // An installer writes straight into the engine's folder; the marker is only written once its program is there.
    private async Task RunInstallerAsync(EngineEntry entry, EngineDownload download, string kind, string file, CancellationToken ct)
    {
        var final = store.FolderOf(entry.Id);
        await UninstallAsync(entry.Id, ct);
        Directory.CreateDirectory(final);
        // The installer needs the right extension to be recognised.
        var named = Path.ChangeExtension(file, kind);
        File.Move(file, named, overwrite: true);
        try
        {
            var info = kind == "msi"
                ? new ProcessStartInfo("msiexec.exe") { ArgumentList = { "/a", named, "/qn", $"TARGETDIR={final}" } }
                : new ProcessStartInfo(named, download.Arguments.Replace("{dir}", final));
            info.UseShellExecute = kind == "exe"; // lets Windows ask for permission when the installer needs it
            info.WorkingDirectory = Path.GetDirectoryName(named)!;
            int code;
            try { code = await RunProcess(info, ct); }
            catch (System.ComponentModel.Win32Exception e) { throw new EngineInstallException($"{entry.Name}'s installer didn't start: {e.Message}"); }
            if (code != 0)
                throw new EngineInstallException(code == 1223 ? $"{entry.Name} needs your permission to install." : $"{entry.Name}'s installer stopped with code {code}.");
            string? location = null;
            if (!File.Exists(Path.Combine(final, download.Executable)))
            {
                // Some installers ignore the folder they are given and use their own.
                location = download.InstallsTo.Select(Environment.ExpandEnvironmentVariables)
                    .FirstOrDefault(d => File.Exists(Path.Combine(d, download.Executable)));
                if (location is null)
                    throw new EngineInstallException($"{entry.Name} installed, but {download.Executable} isn't where it should be.");
            }
            store.WriteMarker(entry.Id, entry.Version, download.Executable, location);
        }
        catch
        {
            TryDeleteFolder(final);
            throw;
        }
        finally
        {
            TryDelete(named);
        }
    }

    /// <summary>Removes an engine, running its own uninstaller first when an installer put it there.</summary>
    public async Task UninstallAsync(string id, CancellationToken ct = default)
    {
        var folder = store.FolderOf(id);
        if (!Directory.Exists(folder)) return;
        var location = store.LocationOf(id) ?? folder;
        var uninstaller = OperatingSystem.IsWindows() && Directory.Exists(location)
            ? Directory.EnumerateFiles(location, "*unins*.exe", SearchOption.TopDirectoryOnly).FirstOrDefault()
            : null;
        if (uninstaller != null)
        {
            try { await RunProcess(new ProcessStartInfo(uninstaller, "/S") { UseShellExecute = true }, ct); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        }
        TryDeleteFolder(folder);
    }

    private static async Task<int> DefaultRunAsync(ProcessStartInfo info, CancellationToken ct)
    {
        using var process = Process.Start(info) ?? throw new EngineInstallException("The installer didn't start.");
        await process.WaitForExitAsync(ct);
        return process.ExitCode;
    }

    private static void TryDeleteFolder(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private async Task DownloadAsync(Uri uri, string path, long expectedSize, IProgress<double>? progress, CancellationToken ct)
    {
        using var response = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? expectedSize;

        await using var input = await response.Content.ReadAsStreamAsync(ct);
        await using var output = File.Create(path);
        var buffer = new byte[81920];
        long done = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
            done += read;
            if (total > 0) progress?.Report(Math.Min(0.9, 0.9 * done / total)); // the last tenth is checking and unpacking
        }
    }

    private static async Task VerifyAsync(string path, string expectedHex, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
        if (!string.Equals(actual, expectedHex.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new EngineInstallException("The download doesn't match its checksum, so it was thrown away.");
    }

    private void Unpack(string zipPath, string folder)
    {
        Directory.CreateDirectory(folder);
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        long written = 0;
        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            var target = Path.GetFullPath(Path.Combine(folder, entry.FullName));
            if (!target.StartsWith(root, StringComparison.Ordinal))
                throw new EngineInstallException("The archive contains a path outside its folder.");
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var input = entry.Open();
            using var output = File.Create(target);
            var buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer)) > 0)
            {
                written += read; // counted as it is written: a lying header doesn't help
                if (written > MaxUnpackedBytes)
                    throw new EngineInstallException("The archive unpacks to far more than expected.");
                output.Write(buffer, 0, read);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}
