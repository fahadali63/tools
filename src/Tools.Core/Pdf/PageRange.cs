namespace Tools.Core.Pdf;

/// <summary>Reads page choices like "1-3,5,8-" (1-based, "8-" means 8 to the end) into 0-based page indexes.</summary>
public static class PageRange
{
    /// <exception cref="FormatException">The text isn't a valid page choice, or a page is outside the document.</exception>
    public static IReadOnlyList<int> Parse(string text, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Enumerable.Range(0, pageCount).ToList();

        var pages = new List<int>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var bounds = part.Split('-', StringSplitOptions.TrimEntries);
            if (bounds.Length is < 1 or > 2) throw new FormatException($"Bad page range: {part}");

            var first = bounds[0].Length == 0 ? 1 : Number(bounds[0]);
            var last = bounds.Length == 1 ? first : bounds[1].Length == 0 ? pageCount : Number(bounds[1]);
            if (first < 1 || last < first || last > pageCount)
                throw new FormatException($"Pages {part} are outside this document ({pageCount} pages).");

            for (var p = first; p <= last; p++)
                pages.Add(p - 1);
        }
        return pages.Count == 0 ? throw new FormatException("No pages chosen.") : pages;
    }

    private static int Number(string s) =>
        int.TryParse(s, out var n) ? n : throw new FormatException($"Not a page number: {s}");
}
