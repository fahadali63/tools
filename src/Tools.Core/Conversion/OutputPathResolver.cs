using Tools.Core.Formats;

namespace Tools.Core.Conversion;

/// <summary>Picks output names. The source is never overwritten; a taken name gets " (2)", " (3)" and so on.</summary>
public static class OutputPathResolver
{
    public static string Resolve(string sourcePath, string extension, string? folder = null, Func<string, bool>? exists = null)
    {
        exists ??= path => File.Exists(path) || Directory.Exists(path);
        var dir = folder ?? Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? ".";
        var name = FormatRegistry.NameWithoutExtension(sourcePath);
        var ext = extension.TrimStart('.');

        var candidate = Path.Combine(dir, $"{name}.{ext}");
        for (var n = 2; exists(candidate) || SamePath(candidate, sourcePath); n++)
            candidate = Path.Combine(dir, $"{name} ({n}).{ext}");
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
