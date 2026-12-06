namespace Tools.Core.Formats;

public enum FormatCategory { Image, Document, Data, Audio, Video, Archive, Other }

/// <summary>One file format: a stable id, a display name and the extensions that mean it.</summary>
public sealed record FileFormat(string Id, string Name, FormatCategory Category, string[] Extensions, bool Writable = true);

/// <summary>Every format the app knows. Add one line here, then give a converter an edge for it.</summary>
public static class FormatRegistry
{
    public static IReadOnlyList<FileFormat> Known { get; } =
    [
        new("png", "PNG", FormatCategory.Image, ["png"]),
        new("jpg", "JPG", FormatCategory.Image, ["jpg", "jpeg", "jpe", "jfif"]),
        new("webp", "WEBP", FormatCategory.Image, ["webp"]),
        new("bmp", "BMP", FormatCategory.Image, ["bmp"]),
        new("gif", "GIF", FormatCategory.Image, ["gif"], Writable: false),
        new("pdf", "PDF", FormatCategory.Document, ["pdf"]),
        new("txt", "TXT", FormatCategory.Document, ["txt", "text", "log"]),
        new("md", "Markdown", FormatCategory.Document, ["md", "markdown"]),
        new("html", "HTML", FormatCategory.Document, ["html", "htm"]),
        new("docx", "Word (DOCX)", FormatCategory.Document, ["docx"]),
        new("doc", "Word 97-2003 (DOC)", FormatCategory.Document, ["doc"], Writable: false),
        new("odt", "OpenDocument Text", FormatCategory.Document, ["odt"]),
        new("rtf", "RTF", FormatCategory.Document, ["rtf"]),
        new("epub", "EPUB", FormatCategory.Document, ["epub"]),
        new("xlsx", "Excel (XLSX)", FormatCategory.Data, ["xlsx"]),
        new("xls", "Excel 97-2003 (XLS)", FormatCategory.Data, ["xls"], Writable: false),
        new("ods", "OpenDocument Spreadsheet", FormatCategory.Data, ["ods"]),
        new("pptx", "PowerPoint (PPTX)", FormatCategory.Document, ["pptx"]),
        new("ppt", "PowerPoint 97-2003 (PPT)", FormatCategory.Document, ["ppt"], Writable: false),
        new("odp", "OpenDocument Presentation", FormatCategory.Document, ["odp"]),
        new("tsv", "TSV", FormatCategory.Data, ["tsv", "tab"]),
        new("json", "JSON", FormatCategory.Data, ["json"]),
        new("yaml", "YAML", FormatCategory.Data, ["yaml", "yml"]),
        new("csv", "CSV", FormatCategory.Data, ["csv"]),
        new("zip", "ZIP", FormatCategory.Archive, ["zip"]),
        new("tar", "TAR", FormatCategory.Archive, ["tar"]),
        new("tgz", "TAR.GZ", FormatCategory.Archive, ["tar.gz", "tgz"]),
        new("mp4", "MP4", FormatCategory.Video, ["mp4", "m4v"]),
        new("mkv", "MKV", FormatCategory.Video, ["mkv"]),
        new("webm", "WEBM", FormatCategory.Video, ["webm"]),
        new("mov", "MOV", FormatCategory.Video, ["mov"]),
        new("avi", "AVI", FormatCategory.Video, ["avi"]),
        new("mp3", "MP3", FormatCategory.Audio, ["mp3"]),
        new("wav", "WAV", FormatCategory.Audio, ["wav"]),
        new("flac", "FLAC", FormatCategory.Audio, ["flac"]),
        new("m4a", "M4A", FormatCategory.Audio, ["m4a"]),
        new("ogg", "OGG", FormatCategory.Audio, ["ogg", "oga"]),
    ];

    private static readonly Dictionary<string, FileFormat> ById =
        Known.ToDictionary(f => f.Id, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, FileFormat> ByExtension =
        Known.SelectMany(f => f.Extensions.Select(e => (e, f))).ToDictionary(x => x.e, x => x.f, StringComparer.OrdinalIgnoreCase);

    public static FileFormat? FindById(string id) => ById.GetValueOrDefault(id);

    /// <summary>Pseudo format for "unpack into a folder".</summary>
    public const string Folder = "folder";

    /// <summary>Finds a format from a file name or path. Knows double extensions like ".tar.gz".</summary>
    public static FileFormat? FindByPath(string path)
    {
        if (path.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
            return FindById("tgz");
        return ByExtension.GetValueOrDefault(Path.GetExtension(path).TrimStart('.'));
    }

    /// <summary>The file name without its format's extension ("a.tar.gz" gives "a").</summary>
    public static string NameWithoutExtension(string path) =>
        path.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFileName(path)[..^7]
            : Path.GetFileNameWithoutExtension(path);
}
