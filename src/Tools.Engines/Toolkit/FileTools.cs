using System.Formats.Tar;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;
using Tools.Core.Toolkit;

namespace Tools.Engines.Toolkit;

/// <summary>A tool that takes files and folders. Folders count as everything inside them.</summary>
public sealed class PathTool(string id, string name, string category, Func<ToolRequest, ToolArgs, CancellationToken, Task<ToolResult>> run, params ToolParam[] parameters) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => category;
    public ToolInput Input => ToolInput.Folder;
    public IReadOnlyList<ToolParam> Params => parameters;

    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default)
    {
        if (request.InputFiles.Count == 0) throw new ToolException("Add a file or folder first.");
        foreach (var p in request.InputFiles)
            if (!File.Exists(p) && !Directory.Exists(p)) throw new ToolException($"Not found: {Path.GetFileName(p.TrimEnd('/', '\\'))}");
        return run(request, new ToolArgs(parameters, request.Values), cancellationToken);
    }

    /// <summary>Every file given, with folders opened up. Each comes with the path to show for it.</summary>
    public static List<(string Path, string Shown)> Expand(IEnumerable<string> inputs, CancellationToken ct = default)
    {
        var list = new List<(string, string)>();
        foreach (var input in inputs)
        {
            if (File.Exists(input)) { list.Add((input, Path.GetFileName(input))); continue; }
            var root = Path.GetFullPath(input).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var label = Path.GetFileName(root);
            foreach (var f in Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                ct.ThrowIfCancellationRequested();
                list.Add((f, Path.Combine(label, Path.GetRelativePath(root, f)).Replace('\\', '/')));
            }
        }
        return list;
    }
}

/// <summary>What a file really is, from its first bytes rather than its name.</summary>
public sealed record FileKind(string Name, string Mime, string Extension);

public static class FileTools
{
    public const string Category = "Files";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Size(long bytes)
    {
        string[] units = ["bytes", "KB", "MB", "GB", "TB"];
        double v = bytes;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return u == 0 ? $"{bytes.ToString("#,0", Inv)} bytes" : $"{v.ToString(v < 10 ? "0.##" : v < 100 ? "0.#" : "0", Inv)} {units[u]}";
    }

    private static bool At(ReadOnlySpan<byte> b, int offset, params byte[] sig) => b.Length >= offset + sig.Length && b.Slice(offset, sig.Length).SequenceEqual(sig);
    private static bool At(ReadOnlySpan<byte> b, int offset, string ascii) => At(b, offset, Encoding.ASCII.GetBytes(ascii));

    public static FileKind Detect(string path)
    {
        var head = new byte[4096];
        int n;
        using (var s = File.OpenRead(path)) n = s.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        var b = head.AsSpan(0, n);
        if (n == 0) return new("Empty file", "application/octet-stream", "");

        if (At(b, 0, 0x89, 0x50, 0x4E, 0x47)) return new("PNG image", "image/png", "png");
        if (At(b, 0, 0xFF, 0xD8, 0xFF)) return new("JPEG image", "image/jpeg", "jpg");
        if (At(b, 0, "GIF8")) return new("GIF image", "image/gif", "gif");
        if (At(b, 0, "RIFF") && At(b, 8, "WEBP")) return new("WebP image", "image/webp", "webp");
        if (At(b, 0, "RIFF") && At(b, 8, "WAVE")) return new("WAV audio", "audio/wav", "wav");
        if (At(b, 0, "RIFF") && At(b, 8, "AVI ")) return new("AVI video", "video/x-msvideo", "avi");
        if (At(b, 0, "BM") && n > 14) return new("BMP image", "image/bmp", "bmp");
        if (At(b, 0, 0x49, 0x49, 0x2A, 0x00) || At(b, 0, 0x4D, 0x4D, 0x00, 0x2A)) return new("TIFF image", "image/tiff", "tif");
        if (At(b, 0, 0x00, 0x00, 0x01, 0x00)) return new("Windows icon", "image/x-icon", "ico");
        if (At(b, 0, "8BPS")) return new("Photoshop document", "image/vnd.adobe.photoshop", "psd");
        if (At(b, 0, "%PDF")) return new("PDF document", "application/pdf", "pdf");
        if (At(b, 4, "ftyp"))
        {
            var brand = Encoding.ASCII.GetString(b.Slice(8, Math.Min(4, n - 8))).Trim();
            return brand switch
            {
                "avif" or "avis" => new("AVIF image", "image/avif", "avif"),
                "heic" or "heix" or "mif1" or "msf1" => new("HEIC image", "image/heic", "heic"),
                "qt" => new("QuickTime video", "video/quicktime", "mov"),
                "M4A" => new("M4A audio", "audio/mp4", "m4a"),
                "3gp4" or "3gp5" or "3g2a" => new("3GP video", "video/3gpp", "3gp"),
                _ => new("MP4 video", "video/mp4", "mp4"),
            };
        }
        if (At(b, 0, 0x1A, 0x45, 0xDF, 0xA3))
            return b.IndexOf("webm"u8) >= 0 ? new("WebM video", "video/webm", "webm") : new("Matroska video", "video/x-matroska", "mkv");
        if (At(b, 0, "FLV")) return new("Flash video", "video/x-flv", "flv");
        if (At(b, 0, "ID3") || n > 1 && b[0] == 0xFF && (b[1] & 0xE0) == 0xE0 && (b[1] & 0x06) != 0) return new("MP3 audio", "audio/mpeg", "mp3");
        if (At(b, 0, "fLaC")) return new("FLAC audio", "audio/flac", "flac");
        if (At(b, 0, "OggS")) return b.IndexOf("OpusHead"u8) >= 0 ? new("Opus audio", "audio/ogg", "opus") : new("Ogg audio", "audio/ogg", "ogg");
        if (At(b, 0, "MThd")) return new("MIDI", "audio/midi", "mid");
        if (At(b, 0, "PK\u0003\u0004") || At(b, 0, "PK\u0005\u0006")) return Zip(path);
        if (At(b, 0, "Rar!")) return new("RAR archive", "application/vnd.rar", "rar");
        if (At(b, 0, 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C)) return new("7-Zip archive", "application/x-7z-compressed", "7z");
        if (At(b, 0, 0x1F, 0x8B)) return new("Gzip archive", "application/gzip", "gz");
        if (At(b, 0, "BZh")) return new("Bzip2 archive", "application/x-bzip2", "bz2");
        if (At(b, 0, 0xFD, 0x37, 0x7A, 0x58, 0x5A, 0x00)) return new("XZ archive", "application/x-xz", "xz");
        if (At(b, 0, 0x28, 0xB5, 0x2F, 0xFD)) return new("Zstandard archive", "application/zstd", "zst");
        if (At(b, 257, "ustar")) return new("TAR archive", "application/x-tar", "tar");
        if (At(b, 0, "wOFF")) return new("WOFF font", "font/woff", "woff");
        if (At(b, 0, "wOF2")) return new("WOFF2 font", "font/woff2", "woff2");
        if (At(b, 0, 0x00, 0x01, 0x00, 0x00) || At(b, 0, "true")) return new("TrueType font", "font/ttf", "ttf");
        if (At(b, 0, "OTTO")) return new("OpenType font", "font/otf", "otf");
        if (At(b, 0, "MZ")) return new("Windows program", "application/vnd.microsoft.portable-executable", "exe");
        if (At(b, 0, 0x7F, 0x45, 0x4C, 0x46)) return new("Linux program (ELF)", "application/x-elf", "");
        if (At(b, 0, 0xCF, 0xFA, 0xED, 0xFE) || At(b, 0, 0xFE, 0xED, 0xFA, 0xCF)) return new("macOS program (Mach-O)", "application/x-mach-binary", "");
        if (At(b, 0, 0xCA, 0xFE, 0xBA, 0xBE)) return new("Java class or macOS universal program", "application/java-vm", "class");
        if (At(b, 0, "SQLite format 3")) return new("SQLite database", "application/vnd.sqlite3", "sqlite");
        if (At(b, 0, 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1)) return new("Old Office document (doc, xls, ppt or msg)", "application/x-ole-storage", "doc");
        if (At(b, 0, "{\\rtf")) return new("Rich text", "application/rtf", "rtf");
        if (At(b, 0, "BEGIN:VCARD")) return new("Contact card", "text/vcard", "vcf");
        if (At(b, 0, "BEGIN:VCALENDAR")) return new("Calendar", "text/calendar", "ics");

        var text = Text(b);
        if (text is null) return new("Binary data", "application/octet-stream", "bin");
        var t = text.TrimStart('﻿', ' ', '\t', '\r', '\n');
        if (t.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase))
            return t.Contains("<svg", StringComparison.OrdinalIgnoreCase) ? new("SVG image", "image/svg+xml", "svg") : new("XML document", "application/xml", "xml");
        if (t.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)) return new("SVG image", "image/svg+xml", "svg");
        if (Regex.IsMatch(t, @"^<(!doctype html|html|head|body)\b", RegexOptions.IgnoreCase)) return new("HTML page", "text/html", "html");
        if (t.StartsWith("#!")) return new("Script", "text/x-shellscript", "sh");
        if (t.StartsWith('{') || t.StartsWith('['))
        {
            try { System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).Dispose(); return new("JSON", "application/json", "json"); } catch (System.Text.Json.JsonException) { }
        }
        var firstLine = t.Split('\n')[0];
        if (firstLine.Count(c => c == ',') >= 1 && t.Split('\n').Take(5).Where(l => l.Trim().Length > 0).Select(l => l.Count(c => c == ',')).Distinct().Count() == 1)
            return new("CSV table", "text/csv", "csv");
        return new("Plain text", "text/plain", "txt");
    }

    /// <summary>The text of the bytes if they look like text (UTF-8 or UTF-16 with a byte order mark), otherwise null.</summary>
    private static string? Text(ReadOnlySpan<byte> b)
    {
        if (At(b, 0, 0xFF, 0xFE)) return Encoding.Unicode.GetString(b[2..]);
        if (At(b, 0, 0xFE, 0xFF)) return Encoding.BigEndianUnicode.GetString(b[2..]);
        var control = 0;
        foreach (var x in b) if (x == 0 || x < 32 && x is not (9 or 10 or 12 or 13 or 27)) control++;
        if (control > b.Length / 100) return null;
        return Encoding.UTF8.GetString(b);
    }

    private static FileKind Zip(string path)
    {
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var names = zip.Entries.Select(e => e.FullName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var mimetype = zip.GetEntry("mimetype") is { } m ? new StreamReader(m.Open()).ReadToEnd().Trim() : "";
            if (mimetype == "application/epub+zip") return new("EPUB e-book", mimetype, "epub");
            if (mimetype.StartsWith("application/vnd.oasis.opendocument.text", StringComparison.Ordinal)) return new("OpenDocument text", mimetype, "odt");
            if (mimetype.StartsWith("application/vnd.oasis.opendocument.spreadsheet", StringComparison.Ordinal)) return new("OpenDocument spreadsheet", mimetype, "ods");
            if (mimetype.StartsWith("application/vnd.oasis.opendocument.presentation", StringComparison.Ordinal)) return new("OpenDocument presentation", mimetype, "odp");
            if (names.Contains("word/document.xml")) return new("Word document", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx");
            if (names.Contains("xl/workbook.xml")) return new("Excel workbook", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "xlsx");
            if (names.Contains("ppt/presentation.xml")) return new("PowerPoint presentation", "application/vnd.openxmlformats-officedocument.presentationml.presentation", "pptx");
            if (names.Contains("AndroidManifest.xml")) return new("Android app", "application/vnd.android.package-archive", "apk");
            if (names.Contains("META-INF/MANIFEST.MF")) return new("Java archive", "application/java-archive", "jar");
        }
        catch (InvalidDataException) { }
        return new("ZIP archive", "application/zip", "zip");
    }

    public static string Hex(byte[] data, long offset)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < data.Length; i += 16)
        {
            sb.Append((offset + i).ToString("X8", Inv)).Append("  ");
            for (var j = 0; j < 16; j++)
            {
                sb.Append(i + j < data.Length ? data[i + j].ToString("X2", Inv) + " " : "   ");
                if (j == 7) sb.Append(' ');
            }
            sb.Append(" |");
            for (var j = 0; j < 16 && i + j < data.Length; j++) sb.Append(data[i + j] is >= 32 and < 127 ? (char)data[i + j] : '.');
            sb.Append("|\n");
        }
        return sb.ToString().TrimEnd();
    }

    private static string HashOf(HashAlgorithm algorithm, string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(algorithm.ComputeHash(s)).ToLowerInvariant();
    }

    public static string Inspect(string path)
    {
        var info = new FileInfo(path);
        var kind = Detect(path);
        var ext = info.Extension.TrimStart('.').ToLowerInvariant();
        var rows = new List<(string, string)>
        {
            ("Name", info.Name), ("Size", $"{Size(info.Length)} ({info.Length.ToString("#,0", Inv)} bytes)"),
            ("Type", $"{kind.Name} ({kind.Mime})"),
        };
        if (kind.Extension.Length > 0 && ext != kind.Extension && !(ext is "jpeg" && kind.Extension == "jpg") && !(ext is "tiff" && kind.Extension == "tif"))
            rows.Add(("Note", $"The name says .{ext} but the content is .{kind.Extension}."));
        rows.Add(("Modified", info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", Inv)));
        rows.Add(("Created", info.CreationTime.ToString("yyyy-MM-dd HH:mm:ss", Inv)));
        if (info.IsReadOnly) rows.Add(("Read only", "yes"));
        if (kind.Mime.StartsWith("image/", StringComparison.Ordinal))
            try
            {
                using var codec = SKCodec.Create(path);
                if (codec is not null) rows.Add(("Dimensions", $"{codec.Info.Width} × {codec.Info.Height} px"));
            }
            catch (Exception) { /* not every image kind can be read */ }
        if (kind.Mime.StartsWith("text/", StringComparison.Ordinal) || kind.Mime is "application/json" or "application/xml" || kind.Extension == "svg")
        {
            var content = File.ReadAllText(path);
            rows.Add(("Lines", TextTools.SplitLines(content.TrimEnd('\n', '\r')).Count.ToString("#,0", Inv)));
            rows.Add(("Characters", content.Length.ToString("#,0", Inv)));
            rows.Add(("Line endings", content.Contains("\r\n") ? "Windows (CRLF)" : content.Contains('\n') ? "Unix (LF)" : "none"));
        }
        rows.Add(("MD5", HashOf(MD5.Create(), path)));
        rows.Add(("SHA-256", HashOf(SHA256.Create(), path)));
        return Fmt.Report([.. rows]);
    }

    public static string SizeReport(List<(string Path, string Shown)> files, int top)
    {
        if (files.Count == 0) return "No files found.";
        var sized = files.Select(f => (f.Shown, Size: new FileInfo(f.Path).Length, Ext: Path.GetExtension(f.Path).TrimStart('.').ToLowerInvariant())).ToList();
        var total = sized.Sum(f => f.Size);
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"{sized.Count.ToString("#,0", Inv)} files, {Size(total)}\n\nBy type\n");
        foreach (var g in sized.GroupBy(f => f.Ext.Length == 0 ? "(none)" : f.Ext).OrderByDescending(g => g.Sum(f => f.Size)))
        {
            var s = g.Sum(f => f.Size);
            sb.Append(CultureInfo.InvariantCulture, $"  {g.Key,-10} {g.Count(),6} files  {Size(s),10}  {(total == 0 ? 0 : 100.0 * s / total),5:0.0}%\n");
        }
        sb.Append("\nLargest\n");
        foreach (var f in sized.OrderByDescending(f => f.Size).Take(top)) sb.Append(CultureInfo.InvariantCulture, $"  {Size(f.Size),10}  {f.Shown}\n");
        return sb.ToString().TrimEnd();
    }

    public static List<List<(string Path, string Shown, long Size)>> Duplicates(List<(string Path, string Shown)> files, CancellationToken ct)
    {
        var groups = new List<List<(string, string, long)>>();
        foreach (var bySize in files.Select(f => (f.Path, f.Shown, Size: new FileInfo(f.Path).Length)).Where(f => f.Size > 0).GroupBy(f => f.Size).Where(g => g.Count() > 1))
        {
            foreach (var byHash in bySize.GroupBy(f => { ct.ThrowIfCancellationRequested(); return HashOf(SHA256.Create(), f.Path); }).Where(g => g.Count() > 1))
                groups.Add(byHash.Select(f => (f.Path, f.Shown, f.Size)).ToList());
        }
        return groups.OrderByDescending(g => g[0].Item3 * (g.Count - 1)).ToList();
    }

    /// <summary>The new name for the nth file (1-based) under a pattern like "{name}-{n}" plus find/replace and case.</summary>
    public static string NewName(string original, int n, ToolArgs a)
    {
        var stem = Path.GetFileNameWithoutExtension(original);
        var ext = Path.GetExtension(original);
        var find = a.Text("find");
        if (find.Length > 0)
            stem = a.Bool("regex")
                ? Regex.Replace(stem, find, a.Text("replace"), RegexOptions.None, TimeSpan.FromSeconds(1))
                : stem.Replace(find, a.Text("replace"), StringComparison.Ordinal);
        var number = (a.Int("start") + n - 1).ToString(Inv).PadLeft(a.Int("padding"), '0');
        var pattern = a.Text("pattern").Trim().Length == 0 ? "{name}" : a.Text("pattern");
        var name = pattern.Replace("{name}", stem).Replace("{n}", number).Replace("{date}", DateTime.Now.ToString("yyyy-MM-dd", Inv)).Replace("{ext}", ext.TrimStart('.'));
        name = a.Choice("case") switch
        {
            "lower" => name.ToLowerInvariant(),
            "upper" => name.ToUpperInvariant(),
            "slug" => TextTools.Slug(name),
            _ => name,
        };
        name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|' ? '_' : c)).Trim().TrimEnd('.');
        if (name.Length == 0) name = number;
        return name + (a.Choice("extension") switch { "lower" => ext.ToLowerInvariant(), "upper" => ext.ToUpperInvariant(), _ => ext });
    }

    public static string Tree(string folder, int maxDepth)
    {
        var sb = new StringBuilder();
        long files = 0, dirs = 0, bytes = 0;
        var root = new DirectoryInfo(folder);
        long Walk(DirectoryInfo dir, string prefix, int depth)
        {
            var entries = dir.EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
                .OrderBy(e => e is FileInfo).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
            long size = 0;
            for (var i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var last = i == entries.Count - 1;
                var line = new StringBuilder(prefix).Append(last ? "└── " : "├── ");
                if (e is DirectoryInfo d)
                {
                    dirs++;
                    var at = sb.Length;
                    if (depth < maxDepth) sb.Append(line).Append(d.Name).Append("/\n");
                    var inner = Walk(d, prefix + (last ? "    " : "│   "), depth + 1);
                    if (depth < maxDepth) sb.Insert(at + line.Length + d.Name.Length + 1, $" ({Size(inner)})");
                    size += inner;
                }
                else if (e is FileInfo f)
                {
                    files++;
                    bytes += f.Length;
                    size += f.Length;
                    if (depth < maxDepth) sb.Append(line).Append(f.Name).Append(CultureInfo.InvariantCulture, $" ({Size(f.Length)})\n");
                }
            }
            return size;
        }
        var total = Walk(root, "", 0);
        return $"{root.Name}/ ({Size(total)})\n{sb}\n{files.ToString("#,0", Inv)} files in {dirs.ToString("#,0", Inv)} folders, {Size(bytes)}";
    }

    public static string ListArchive(string path)
    {
        var rows = new List<(string Name, long Size, long Packed, DateTimeOffset When)>();
        switch (ArchiveTools.FormatOf(path))
        {
            case "zip":
                using (var zip = ZipFile.OpenRead(path))
                    rows.AddRange(zip.Entries.Select(e => (e.FullName, e.Length, e.CompressedLength, e.LastWriteTime)));
                break;
            default:
                using (var file = File.OpenRead(path))
                using (var stream = ArchiveTools.FormatOf(path) == "tgz" ? (Stream)new GZipStream(file, CompressionMode.Decompress) : file)
                using (var tar = new TarReader(stream))
                    while (tar.GetNextEntry() is { } e)
                        rows.Add((e.Name + (e.EntryType == TarEntryType.Directory && !e.Name.EndsWith('/') ? "/" : ""), e.Length, -1, e.ModificationTime));
                break;
        }
        var files = rows.Where(r => !r.Name.EndsWith('/')).ToList();
        var sb = new StringBuilder();
        foreach (var r in rows.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
            sb.Append(CultureInfo.InvariantCulture, $"{(r.Name.EndsWith('/') ? "" : Size(r.Size)),10}  {r.When:yyyy-MM-dd HH:mm}  {r.Name}\n");
        var packed = files.Where(f => f.Packed >= 0).Sum(f => f.Packed);
        var unpacked = files.Sum(f => f.Size);
        sb.Append(CultureInfo.InvariantCulture, $"\n{files.Count.ToString("#,0", Inv)} files, {Size(unpacked)} unpacked");
        if (packed > 0 && unpacked > 0) sb.Append(CultureInfo.InvariantCulture, $", {Size(packed)} packed ({100.0 * packed / unpacked:0}%)");
        return sb.ToString();
    }

    private static string Archive(Func<string> work)
    {
        try { return work(); }
        catch (InvalidDataException e) { throw new ToolException(e.Message); }
    }

    private static string Folder(ToolRequest r, string name)
    {
        var first = r.InputFiles[0].TrimEnd('/', '\\');
        var parent = r.OutputFolder ?? Path.GetDirectoryName(Path.GetFullPath(first))!;
        var path = Path.Combine(parent, name);
        for (var i = 2; Directory.Exists(path) || File.Exists(path); i++) path = Path.Combine(parent, $"{name} ({i})");
        Directory.CreateDirectory(path);
        return path;
    }

    public static string ImagesToPdf(IReadOnlyList<string> images, string output, string pageSize, float margin, int quality, CancellationToken ct)
    {
        (float W, float H)? paper = pageSize switch { "a4" => (595.28f, 841.89f), "letter" => (612f, 792f), "a3" => (841.89f, 1190.55f), "legal" => (612f, 1008f), _ => null };
        using (var stream = File.Create(output))
        using (var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { EncodingQuality = quality, Creator = "Tools", Producer = "Tools" }))
        {
            foreach (var path in images)
            {
                ct.ThrowIfCancellationRequested();
                using var bitmap = Img.Load(path);
                using var image = SKImage.FromBitmap(bitmap);
                float iw = bitmap.Width * 0.75f, ih = bitmap.Height * 0.75f; // 96 dpi pixels to points
                float pw, ph;
                if (paper is { } p)
                {
                    var landscape = iw > ih;
                    (pw, ph) = landscape ? (p.H, p.W) : (p.W, p.H);
                }
                else (pw, ph) = (iw + 2 * margin, ih + 2 * margin);
                var scale = Math.Min((pw - 2 * margin) / iw, (ph - 2 * margin) / ih);
                if (paper is null) scale = 1;
                float dw = iw * scale, dh = ih * scale;
                using var canvas = doc.BeginPage(pw, ph);
                canvas.DrawImage(image, SKRect.Create((pw - dw) / 2, (ph - dh) / 2, dw, dh), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                doc.EndPage();
            }
            doc.Close();
        }
        return output;
    }

    public static IEnumerable<ITool> All()
    {
        yield return new FileTool("file-type-detector", "What kind of file is this?", Category, ToolInput.Files, (r, _, _) => Task.FromResult(ToolResult.OfText(string.Join("\n\n",
            r.InputFiles.Select(f =>
            {
                var k = Detect(f);
                var ext = Path.GetExtension(f).TrimStart('.').ToLowerInvariant();
                var match = k.Extension.Length == 0 || ext == k.Extension || ext is "jpeg" && k.Extension == "jpg" || ext is "tiff" && k.Extension == "tif" ? "" : $"\nNote: named .{ext} but looks like .{k.Extension}";
                return $"{Path.GetFileName(f)}\nType: {k.Name}\nMIME: {k.Mime}{(k.Extension.Length > 0 ? $"\nUsual extension: .{k.Extension}" : "")}{match}";
            })))));

        yield return new FileTool("hex-viewer", "Hex viewer", Category, ToolInput.File, (r, a, _) =>
        {
            using var s = File.OpenRead(r.InputFiles[0]);
            var offset = (long)Math.Max(0, a.Number("offset"));
            if (offset >= s.Length && s.Length > 0) throw new ToolException($"The file is only {s.Length.ToString("#,0", Inv)} bytes long.");
            s.Position = offset;
            var data = new byte[(int)Math.Min(a.Int("length"), s.Length - offset)];
            s.ReadExactly(data);
            return Task.FromResult(ToolResult.OfText(data.Length == 0 ? "The file is empty." : Hex(data, offset)));
        }, new ToolParam("offset", "Start at byte", ParamType.Number, "0", Min: 0), new ToolParam("length", "Bytes to show", ParamType.Number, "1024", Min: 16, Max: 1048576));

        yield return new FileTool("file-inspector", "File inspector", Category, ToolInput.Files, (r, _, ct) => Task.Run(() =>
            ToolResult.OfText(string.Join("\n\n", r.InputFiles.Select(Inspect))), ct));

        yield return new PathTool("file-size-analyzer", "What is taking up space?", Category, (r, a, ct) => Task.Run(() =>
            ToolResult.OfText(SizeReport(PathTool.Expand(r.InputFiles, ct), a.Int("top"))), ct),
            new ToolParam("top", "Largest files to list", ParamType.Number, "20", Min: 1, Max: 500));

        yield return new PathTool("duplicate-files", "Find duplicate files", Category, (r, _, ct) => Task.Run(() =>
        {
            var groups = Duplicates(PathTool.Expand(r.InputFiles, ct), ct);
            if (groups.Count == 0) return ToolResult.OfText("No duplicates found.");
            var wasted = groups.Sum(g => g[0].Size * (g.Count - 1));
            var sb = new StringBuilder($"{groups.Count} sets of identical files. Removing the extra copies would free {Size(wasted)}.\n");
            foreach (var g in groups) sb.Append(CultureInfo.InvariantCulture, $"\n{g.Count} copies, {Size(g[0].Size)} each\n").Append(string.Concat(g.Select(f => $"  {f.Shown}\n")));
            return ToolResult.OfText(sb.ToString().TrimEnd());
        }, ct));

        yield return new FileTool("batch-rename", "Batch rename", Category, ToolInput.Files, (r, a, ct) => Task.Run(() =>
        {
            var inPlace = a.Choice("mode") == "rename";
            var target = inPlace ? null : Folder(r, "renamed");
            var outputs = new List<string>();
            var lines = new List<string>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.InputFiles.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var source = r.InputFiles[i];
                var name = NewName(Path.GetFileName(source), i + 1, a);
                var dir = target ?? Path.GetDirectoryName(Path.GetFullPath(source))!;
                var dest = Path.Combine(dir, name);
                for (var k = 2; taken.Contains(dest) || (File.Exists(dest) && !string.Equals(Path.GetFullPath(dest), Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)); k++)
                    dest = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(name)} ({k}){Path.GetExtension(name)}");
                taken.Add(dest);
                if (inPlace) File.Move(source, dest); else File.Copy(source, dest);
                outputs.Add(dest);
                lines.Add($"{Path.GetFileName(source)}  →  {Path.GetFileName(dest)}");
            }
            return new ToolResult(string.Join("\n", lines), outputs);
        }, ct),
            new ToolParam("pattern", "New name ({name}, {n}, {date}, {ext})", ParamType.Text, "{name}"),
            new ToolParam("find", "Find", ParamType.Text, ""), new ToolParam("replace", "Replace with", ParamType.Text, ""),
            new ToolParam("regex", "Find is a regex", ParamType.Bool, "false"),
            new ToolParam("start", "Numbers start at", ParamType.Number, "1", Min: 0), new ToolParam("padding", "Digits", ParamType.Number, "2", Min: 1, Max: 10),
            new ToolParam("case", "Case", ParamType.Choice, "keep", ["keep", "lower", "upper", "slug"]),
            new ToolParam("extension", "Extension", ParamType.Choice, "keep", ["keep", "lower", "upper"]),
            new ToolParam("mode", "Originals", ParamType.Choice, "copy", ["copy", "rename"]));

        yield return new PathTool("folder-inspector", "Folder tree", Category, (r, a, ct) => Task.Run(() =>
            ToolResult.OfText(string.Join("\n\n", r.InputFiles.Select(p => Directory.Exists(p) ? Tree(p, a.Int("depth")) : Inspect(p)))), ct),
            new ToolParam("depth", "Levels to show", ParamType.Number, "3", Min: 1, Max: 20));

        yield return new PathTool("zip-create", "Make a ZIP", Category, (r, a, ct) => Task.Run(() =>
        {
            var first = r.InputFiles[0].TrimEnd('/', '\\');
            var name = a.Text("name").Trim().Length > 0 ? a.Text("name").Trim() : r.InputFiles.Count == 1 ? Path.GetFileNameWithoutExtension(first) : "archive";
            var format = a.Choice("format");
            var output = SecurityTools.Output(first, r.OutputFolder, $"{name}.{(format == "tgz" ? "tar.gz" : format)}");
            ArchiveTools.Pack(r.InputFiles.Select(p => p.TrimEnd('/', '\\')).ToList(), output, format, ct);
            return new ToolResult($"{Path.GetFileName(output)}: {Size(new FileInfo(output).Length)}", [output]);
        }, ct), new ToolParam("name", "Archive name", ParamType.Text, ""), new ToolParam("format", "Format", ParamType.Choice, "zip", ["zip", "tar", "tgz"]));

        yield return new FileTool("zip-browser", "Look inside an archive", Category, ToolInput.File, (r, _, _) =>
            Task.FromResult(ToolResult.OfText(Archive(() => ListArchive(r.InputFiles[0])))));

        yield return new FileTool("zip-tool", "Extract an archive", Category, ToolInput.File, (r, _, ct) => Task.Run(() =>
        {
            var archive = r.InputFiles[0];
            var stem = Path.GetFileName(archive);
            foreach (var ext in new[] { ".tar.gz", ".tgz", ".zip", ".tar" })
                if (stem.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) { stem = stem[..^ext.Length]; break; }
            var folder = Folder(r, stem);
            Archive(() => { ArchiveTools.Extract(archive, folder, ct); return ""; });
            var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList();
            return new ToolResult($"{files.Count} files extracted to {folder}", files);
        }, ct));

        yield return new FileTool("images-to-pdf", "Images to PDF", PdfPageTools.Category, ToolInput.Files, (r, a, ct) => Task.Run(() =>
        {
            var output = SecurityTools.Output(r.InputFiles[0], r.OutputFolder, $"{(r.InputFiles.Count == 1 ? Path.GetFileNameWithoutExtension(r.InputFiles[0]) : "images")}.pdf");
            return new ToolResult(null, [ImagesToPdf(r.InputFiles, output, a.Choice("page"), (float)a.Number("margin"), a.Int("quality"), ct)]);
        }, ct), new ToolParam("page", "Page size", ParamType.Choice, "a4", ["a4", "letter", "a3", "legal", "fit"]),
            new ToolParam("margin", "Margin (pt)", ParamType.Number, "24", Min: 0, Max: 200),
            new ToolParam("quality", "JPEG quality (101 = lossless)", ParamType.Number, "85", Min: 1, Max: 101));
    }
}
