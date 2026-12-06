using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;
using Tools.Core.Conversion;
using Tools.Core.Pdf;

namespace Tools.Engines;

/// <summary>
/// PDF page work with PdfPig's writer: merge, split, pick pages. Pages are copied, not redrawn, so text stays text.
/// Bookmarks and form fields are not carried over yet.
/// </summary>
public static class PdfTools
{
    public static int PageCount(string path)
    {
        using var doc = PdfDocument.Open(path);
        return doc.NumberOfPages;
    }

    /// <summary>Joins PDFs in the order given into one file.</summary>
    public static void Merge(IReadOnlyList<string> inputs, string output, CancellationToken ct = default)
    {
        if (inputs.Count == 0) throw new ArgumentException("Nothing to merge.", nameof(inputs));
        var files = new List<byte[]>();
        foreach (var path in inputs)
        {
            ct.ThrowIfCancellationRequested();
            files.Add(File.ReadAllBytes(path));
        }
        File.WriteAllBytes(output, PdfMerger.Merge(files));
    }

    /// <summary>Writes the chosen pages, e.g. "1-3,5", into one new PDF.</summary>
    public static void ExtractPages(string input, string output, string pages, CancellationToken ct = default)
    {
        var bytes = File.ReadAllBytes(input);
        ct.ThrowIfCancellationRequested();
        File.WriteAllBytes(output, Pick(bytes, PageRange.Parse(pages, PageCount(input))));
    }

    /// <summary>
    /// Splits into parts of <paramref name="pagesPerPart"/> pages each (the last may be shorter). Parts are named
    /// "name_part1.pdf" and so on, next to the source or in <paramref name="folder"/>, never over an existing file.
    /// </summary>
    public static IReadOnlyList<string> Split(string input, int pagesPerPart, string? folder = null, CancellationToken ct = default)
    {
        if (pagesPerPart < 1) throw new ArgumentOutOfRangeException(nameof(pagesPerPart));
        var bytes = File.ReadAllBytes(input);
        var count = PageCount(input);
        var outputs = new List<string>();
        var baseName = Path.GetFileNameWithoutExtension(input);
        var dir = Path.GetDirectoryName(Path.GetFullPath(input))!;
        var part = 1;
        for (var start = 0; start < count; start += pagesPerPart, part++)
        {
            ct.ThrowIfCancellationRequested();
            var indexes = Enumerable.Range(start, Math.Min(pagesPerPart, count - start)).ToList();
            var path = OutputPathResolver.Resolve(Path.Combine(dir, $"{baseName}_part{part}.pdf"), "pdf", folder);
            File.WriteAllBytes(path, Pick(bytes, indexes));
            outputs.Add(path);
        }
        return outputs;
    }

    /// <summary>PdfPig's merger takes 1-based page numbers.</summary>
    private static byte[] Pick(byte[] pdf, IReadOnlyList<int> zeroBasedPages) =>
        PdfMerger.Merge([pdf], [zeroBasedPages.Select(p => p + 1).ToList()]);
}
