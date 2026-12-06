using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Tools.Core.Conversion;
using Tools.Core.Pdf;

namespace Tools.Engines;

/// <summary>PDF page work with PDFsharp: merge, split, pick pages. Pages are copied, never redrawn, so text stays text.</summary>
public static class PdfSharpTools
{
    public static int PageCount(string path)
    {
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.InformationOnly);
        return doc.PageCount;
    }

    /// <summary>Joins PDFs in the order given into one file.</summary>
    public static void Merge(IReadOnlyList<string> inputs, string output, CancellationToken ct = default)
    {
        if (inputs.Count == 0) throw new ArgumentException("Nothing to merge.", nameof(inputs));
        using var merged = new PdfDocument();
        foreach (var path in inputs)
        {
            ct.ThrowIfCancellationRequested();
            using var source = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            foreach (var page in source.Pages)
                merged.AddPage(page);
        }
        merged.Save(output);
    }

    /// <summary>Writes the chosen pages, e.g. "1-3,5", into one new PDF.</summary>
    public static void ExtractPages(string input, string output, string pages, CancellationToken ct = default)
    {
        using var source = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        var indexes = PageRange.Parse(pages, source.PageCount);
        using var result = new PdfDocument();
        foreach (var i in indexes)
        {
            ct.ThrowIfCancellationRequested();
            result.AddPage(source.Pages[i]);
        }
        result.Save(output);
    }

    /// <summary>
    /// Splits into parts of <paramref name="pagesPerPart"/> pages each (the last may be shorter). Parts are named
    /// "name_part1.pdf" and so on, next to the source or in <paramref name="folder"/>, never over an existing file.
    /// </summary>
    public static IReadOnlyList<string> Split(string input, int pagesPerPart, string? folder = null, CancellationToken ct = default)
    {
        if (pagesPerPart < 1) throw new ArgumentOutOfRangeException(nameof(pagesPerPart));
        using var source = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        var outputs = new List<string>();
        var baseName = Path.GetFileNameWithoutExtension(input);
        var part = 1;
        for (var start = 0; start < source.PageCount; start += pagesPerPart, part++)
        {
            ct.ThrowIfCancellationRequested();
            using var doc = new PdfDocument();
            for (var i = start; i < Math.Min(start + pagesPerPart, source.PageCount); i++)
                doc.AddPage(source.Pages[i]);
            var path = OutputPathResolver.Resolve(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(input))!, $"{baseName}_part{part}.pdf"), "pdf", folder);
            doc.Save(path);
            outputs.Add(path);
        }
        return outputs;
    }
}
