namespace Tools.Core.Conversion;

/// <summary>Picks the output file name. The source is never overwritten; a taken name gets " (2)", " (3)" and so on.</summary>
public static class OutputPathResolver
{
    public static string Resolve(string sourcePath, string extension, string? folder = null, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var dir = folder ?? Path.GetDirectoryName(Path.GetFullPath(sourcePath)) ?? ".";
        var name = Path.GetFileNameWithoutExtension(sourcePath);
        var ext = extension.TrimStart('.');

        var candidate = Path.Combine(dir, $"{name}.{ext}");
        for (var n = 2; exists(candidate) || SamePath(candidate, sourcePath); n++)
            candidate = Path.Combine(dir, $"{name} ({n}).{ext}");
        return candidate;
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.GetFullPath(a), Path.GetFullPath(b),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
