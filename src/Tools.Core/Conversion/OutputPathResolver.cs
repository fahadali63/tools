using Tools.Core.Formats;

namespace Tools.Core.Conversion;

/// <summary>Picks output names. The source is never overwritten; a taken name gets " (2)", " (3)" and so on.</summary>
public static class OutputPathResolver
{
    /// <summary>The source's name with a new extension, next to it or in <paramref name="folder"/>.</summary>
    public static string Resolve(string sourcePath, string extension, string? folder = null, Func<string, bool>? exists = null) =>
        Named(sourcePath, FormatRegistry.NameWithoutExtension(sourcePath), extension, folder, exists);

    /// <summary>
    /// A file called <paramref name="name"/>.<paramref name="extension"/> beside <paramref name="sourcePath"/> (or in
    /// <paramref name="folder"/>), numbered when taken and never the source itself.
    /// </summary>
    public static string Named(string sourcePath, string name, string extension, string? folder = null, Func<string, bool>? exists = null)
    {
        exists ??= path => File.Exists(path) || Directory.Exists(path);
        var dir = folder ?? Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? ".";
        var ext = extension.TrimStart('.');

        var dot = ext.Length > 0 ? "." + ext : "";
        var candidate = Path.Combine(dir, name + dot);
        for (var n = 2; exists(candidate) || SamePath(candidate, sourcePath); n++)
            candidate = Path.Combine(dir, $"{name} ({n}){dot}");
        return candidate;
    }

    /// <summary>A folder named after the source (for unpacking), next to it or inside <paramref name="folder"/>.</summary>
    public static string ResolveFolder(string sourcePath, string? folder = null)
    {
        var dir = folder ?? Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? ".";
        var name = FormatRegistry.NameWithoutExtension(sourcePath);
        var candidate = Path.Combine(dir, name);
        for (var n = 2; File.Exists(candidate) || Directory.Exists(candidate); n++)
            candidate = Path.Combine(dir, $"{name} ({n})");
        return candidate;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
