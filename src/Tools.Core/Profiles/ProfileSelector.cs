namespace Tools.Core.Profiles;

/// <summary>Picks which donut to show for a set of dragged files.</summary>
public static class ProfileSelector
{
    /// <summary>
    /// The first normal profile that lists every file's extension; else, for a mix, the first mixed profile whose
    /// extensions cover the files, preferring one with extensions over the catch-all (empty list). Null when none fits.
    /// </summary>
    public static ToolbarProfile? Select(IReadOnlyList<ToolbarProfile> profiles, IEnumerable<string> files)
    {
        var exts = files.Select(f => Path.GetExtension(f).TrimStart('.').ToLowerInvariant()).ToList();
        if (exts.Count == 0 || exts.Any(e => e.Length == 0))
            return profiles.FirstOrDefault(p => p.IsFallback && p.Extensions.Count == 0);

        static bool Covers(ToolbarProfile p, List<string> exts) =>
            exts.All(e => p.Extensions.Contains(e, StringComparer.OrdinalIgnoreCase));

        var normal = profiles.FirstOrDefault(p => !p.IsFallback && Covers(p, exts));
        if (normal is not null) return normal;

        return profiles.FirstOrDefault(p => p.IsFallback && p.Extensions.Count > 0 && Covers(p, exts))
               ?? profiles.FirstOrDefault(p => p.IsFallback && p.Extensions.Count == 0);
    }
}
