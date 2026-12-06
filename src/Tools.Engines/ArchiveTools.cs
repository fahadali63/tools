using System.Formats.Tar;
using System.IO.Compression;
using Tools.Core.Formats;

namespace Tools.Engines;

/// <summary>
/// ZIP, TAR and TAR.GZ, with .NET's own readers and writers. Unpacking never writes outside its folder, never creates
/// links, and stops past a size limit, so a hostile archive can't overwrite files or fill the disk.
/// </summary>
public static class ArchiveTools
{
    /// <summary>Most an archive may unpack to.</summary>
    public static long MaxUnpackedBytes { get; set; } = 16L * 1024 * 1024 * 1024;

    public static string FormatOf(string path)
    {
        var id = FormatRegistry.FindByPath(path)?.Id;
        return id is "zip" or "tar" or "tgz" ? id : throw new InvalidDataException("Not a ZIP, TAR or TAR.GZ archive.");
    }

    // ---- packing ----

    public static void Pack(IReadOnlyList<string> paths, string output, string format, CancellationToken ct = default)
    {
        var entries = Entries(paths).ToList();
        using var file = File.Create(output);
        switch (format)
        {
            case "zip":
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                    foreach (var (full, name) in entries)
                    {
                        ct.ThrowIfCancellationRequested();
                        if (full is null) zip.CreateEntry(name + "/");
                        else zip.CreateEntryFromFile(full, name, CompressionLevel.Optimal);
                    }
                break;
            case "tar":
                WriteTar(file, entries, ct);
                break;
            case "tgz":
                using (var gz = new GZipStream(file, CompressionLevel.Optimal))
                    WriteTar(gz, entries, ct);
                break;
            default:
                throw new NotSupportedException($"Can't pack {format}.");
        }
    }

    private static void WriteTar(Stream stream, List<(string? Full, string Name)> entries, CancellationToken ct)
    {
        using var tar = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true);
        foreach (var (full, name) in entries)
        {
            ct.ThrowIfCancellationRequested();
            if (full is null) tar.WriteEntry(new PaxTarEntry(TarEntryType.Directory, name + "/"));
            else tar.WriteEntry(full, name);
        }
    }

    /// <summary>Files (Full = path) and empty-or-not folders (Full = null), with names relative to what was dropped. Links are skipped.</summary>
    private static IEnumerable<(string? Full, string Name)> Entries(IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
        {
            var full = Path.GetFullPath(path);
            if (File.Exists(full))
            {
                if (!IsLink(full)) yield return (full, Path.GetFileName(full));
                continue;
            }
            if (!Directory.Exists(full) || IsLink(full)) continue;

            var root = Path.GetDirectoryName(full.TrimEnd(Path.DirectorySeparatorChar))!;
            foreach (var item in Walk(full))
            {
                var name = Path.GetRelativePath(root, item).Replace('\\', '/');
                yield return (File.Exists(item) ? item : null, name);
            }
        }
    }

    private static IEnumerable<string> Walk(string folder)
    {
        yield return folder;
        foreach (var file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
            if (!IsLink(file)) yield return file;
        foreach (var sub in Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal))
            if (!IsLink(sub))
                foreach (var item in Walk(sub)) yield return item;
    }

    private static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null || new DirectoryInfo(path).LinkTarget is not null;

    // ---- unpacking ----

    public static void Extract(string archive, string folder, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        long written = 0;

        string Target(string name)
        {
            var target = Path.GetFullPath(Path.Combine(root, name.Replace('\\', '/')));
            if (!target.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("The archive has a path outside its folder, so it wasn't unpacked.");
            return target;
        }

        void Copy(Stream input, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var output = File.Create(target);
            var buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                written += read; // counted while writing: a header that lies about the size doesn't help
                if (written > MaxUnpackedBytes)
                    throw new InvalidDataException("The archive unpacks to far too much data, so it was stopped.");
                output.Write(buffer, 0, read);
            }
        }

        switch (FormatOf(archive))
        {
            case "zip":
                using (var zip = ZipFile.OpenRead(archive))
                    foreach (var entry in zip.Entries)
                    {
                        var target = Target(entry.FullName);
                        if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
                        using var input = entry.Open();
                        Copy(input, target);
                    }
                break;
            case "tar":
                using (var file = File.OpenRead(archive))
                    ReadTar(file, Target, Copy);
                break;
            case "tgz":
                using (var file = File.OpenRead(archive))
                using (var gz = new GZipStream(file, CompressionMode.Decompress))
                    ReadTar(gz, Target, Copy);
                break;
        }
    }

    private static void ReadTar(Stream stream, Func<string, string> target, Action<Stream, string> copy)
    {
        using var tar = new TarReader(stream);
        while (tar.GetNextEntry() is { } entry)
        {
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    Directory.CreateDirectory(target(entry.Name));
                    break;
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile:
                    if (entry.DataStream is { } data) copy(data, target(entry.Name));
                    else
                    {
                        var path = target(entry.Name);
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        File.Create(path).Dispose();
                    }
                    break;
                // Links, devices and the like are never created.
            }
        }
    }
}
