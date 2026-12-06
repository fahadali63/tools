using SkiaSharp;
using Tools.Core.Pdf;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class PdfToolsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-pdf").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private string MakePdf(string name, int pages)
    {
        var path = Path.Combine(_dir, name);
        using var stream = File.Create(path);
        using var document = SKDocument.CreatePdf(stream);
        for (var i = 0; i < pages; i++)
        {
            using var canvas = document.BeginPage(200, 100);
            canvas.Clear(SKColors.White);
            document.EndPage();
        }
        document.Close();
        return path;
    }

    [Theory]
    [InlineData("", 4, new[] { 0, 1, 2, 3 })]
    [InlineData("1-3,5", 6, new[] { 0, 1, 2, 4 })]
    [InlineData("2-", 4, new[] { 1, 2, 3 })]
    [InlineData(" 3 ", 4, new[] { 2 })]
    public void Page_ranges_parse(string text, int count, int[] expected) =>
        Assert.Equal(expected, PageRange.Parse(text, count));

    [Theory]
    [InlineData("0")]
    [InlineData("5")]
    [InlineData("3-1")]
    [InlineData("a")]
    [InlineData("1-2-3")]
    public void Bad_page_ranges_are_refused(string text) =>
        Assert.Throws<FormatException>(() => PageRange.Parse(text, 4));

    [Fact]
    public void Merge_adds_up_the_pages_in_order()
    {
        var merged = Path.Combine(_dir, "merged.pdf");
        PdfSharpTools.Merge([MakePdf("a.pdf", 2), MakePdf("b.pdf", 3)], merged);
        Assert.Equal(5, PdfSharpTools.PageCount(merged));
    }

    [Fact]
    public void Extract_keeps_only_the_chosen_pages()
    {
        var output = Path.Combine(_dir, "some.pdf");
        PdfSharpTools.ExtractPages(MakePdf("src.pdf", 6), output, "2-3,6");
        Assert.Equal(3, PdfSharpTools.PageCount(output));
    }

    [Fact]
    public void Split_makes_parts_and_never_overwrites()
    {
        var source = MakePdf("book.pdf", 5);
        var parts = PdfSharpTools.Split(source, 2);
        Assert.Equal([2, 2, 1], parts.Select(PdfSharpTools.PageCount));
        Assert.All(parts, p => Assert.StartsWith("book_part", Path.GetFileName(p)));

        var again = PdfSharpTools.Split(source, 2);
        Assert.Empty(again.Intersect(parts));
    }
}
