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
        new("json", "JSON", FormatCategory.Data, ["json"]),
        new("yaml", "YAML", FormatCategory.Data, ["yaml", "yml"]),
        new("csv", "CSV", FormatCategory.Data, ["csv"]),
    ];

    private static readonly Dictionary<string, FileFormat> ById =
        Known.ToDictionary(f => f.Id, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, FileFormat> ByExtension =
        Known.SelectMany(f => f.Extensions.Select(e => (e, f))).ToDictionary(x => x.e, x => x.f, StringComparer.OrdinalIgnoreCase);

    public static FileFormat? FindById(string id) => ById.GetValueOrDefault(id);

    /// <summary>Finds a format from a file name or path.</summary>
    public static FileFormat? FindByPath(string path) =>
        ByExtension.GetValueOrDefault(Path.GetExtension(path).TrimStart('.'));
}
