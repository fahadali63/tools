using SkiaSharp;
using Tools.Core.Toolkit;
using Tools.Engines;
using Tools.Engines.Toolkit;
using UglyToad.PdfPig;
using Xunit;

namespace Tools.Core.Tests;

public class PdfToolsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-pdf").FullName;
    private readonly ToolCatalog _catalog = EngineRegistry.CreateTools();
    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>A PDF whose page N says "Page N" (and an email on page 1), with pages 200x300 pt.</summary>
    private string Sample(int pages = 4, string name = "s.pdf")
    {
        var path = Path.Combine(_dir, name);
        using var stream = File.Create(path);
        using var document = SKDocument.CreatePdf(stream);
        using var font = new SKFont(SKTypeface.Default, 20);
        using var paint = new SKPaint { Color = SKColors.Black };
        for (var i = 1; i <= pages; i++)
        {
            var canvas = document.BeginPage(200, 300);
            canvas.DrawText($"Page {i}", 20, 60, font, paint);
            if (i == 1) canvas.DrawText("ada@example.com", 20, 120, font, paint);
            document.EndPage();
        }
        document.Close();
        return path;
    }

    private async Task<ToolResult> Run(string id, IReadOnlyList<string> files, params (string Key, string Value)[] values) =>
        await _catalog.Get(id).RunAsync(new ToolRequest(null, files, values.ToDictionary(v => v.Key, v => v.Value)));

    private static List<string> PageTexts(string path)
    {
        using var doc = PdfDocument.Open(path);
        return doc.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))).ToList();
    }

    [Fact]
    public async Task Rotate_marks_the_pages()
    {
        var output = (await Run("pdf-rotate", [Sample()], ("degrees", "90"), ("pages", "2"))).Files[0];
        using var doc = PdfDocument.Open(output);
        Assert.Equal(0, doc.GetPage(1).Rotation.Value);
        Assert.Equal(90, doc.GetPage(2).Rotation.Value);
    }

    [Fact]
    public async Task Page_picking_tools()
    {
        var pdf = Sample();
        Assert.Equal(["Page 1", "Page 3", "Page 4"], PageTexts((await Run("pdf-delete-pages", [pdf], ("pages", "2"))).Files[0]).Select(First));
        Assert.Equal(["Page 3", "Page 1", "Page 2", "Page 4"], PageTexts((await Run("pdf-reorder", [pdf], ("order", "3,1,2,4"))).Files[0]).Select(First));
        Assert.Equal(["Page 4", "Page 3", "Page 2", "Page 1"], PageTexts((await Run("pdf-reverse", [pdf])).Files[0]).Select(First));
        Assert.Equal(["Page 2", "Page 4"], PageTexts((await Run("pdf-extract-odd-even", [pdf], ("which", "even"))).Files[0]).Select(First));
        Assert.Equal(["Page 2", "Page 3"], PageTexts((await Run("pdf-extract", [pdf], ("pages", "2-3"))).Files[0]).Select(First));
        await Assert.ThrowsAsync<ToolException>(() => Run("pdf-delete-pages", [pdf], ("pages", "1-4")));
    }

    private static string First(string text) => string.Join(" ", text.Split(' ').Take(2));

    [Fact]
    public async Task Merge_and_split()
    {
        var a = Sample(2, "a.pdf");
        var b = Sample(3, "b.pdf");
        var merged = (await Run("pdf-merge", [a, b])).Files[0];
        Assert.Equal(5, PageTexts(merged).Count);

        var parts = (await _catalog.Get("pdf-split").RunAsync(new ToolRequest(null, [merged], new Dictionary<string, string> { ["mode"] = "every", ["every"] = "2" }))).Files;
        Assert.Equal(3, parts.Count);
        Assert.Single(PageTexts(parts[2]));
    }

    [Fact]
    public async Task Page_numbers_are_real_text()
    {
        var output = (await Run("pdf-page-numbers", [Sample(3)])).Files[0];
        var texts = PageTexts(output);
        Assert.Contains("2 / 3", texts[1]);
        Assert.Contains("Page 2", texts[1]); // original text kept
    }

    [Fact]
    public async Task Protect_then_unlock()
    {
        var locked = (await Run("pdf-protect", [Sample(2)], ("userPassword", "s3cret"))).Files[0];
        Assert.ThrowsAny<Exception>(() => { using var d = PdfDocument.Open(locked); _ = d.NumberOfPages; });
        await Assert.ThrowsAnyAsync<Exception>(() => Run("pdf-unlock", [locked], ("password", "wrong")));

        var open = (await Run("pdf-unlock", [locked], ("password", "s3cret"))).Files[0];
        Assert.Equal(["Page 1", "Page 2"], PageTexts(open).Select(First));
    }

    [Fact]
    public async Task N_up_and_booklet_reduce_sheets()
    {
        var pdf = Sample(4);
        Assert.Equal(2, PageTexts((await Run("pdf-n-up", [pdf], ("perSheet", "2"))).Files[0]).Count);
        Assert.Single(PageTexts((await Run("pdf-n-up", [pdf], ("perSheet", "4"))).Files[0]));
        Assert.Equal(2, PageTexts((await Run("pdf-booklet", [pdf])).Files[0]).Count);
        Assert.Equal(new List<(int Left, int Right)> { (3, 0), (1, 2) }, PdfPageTools.BookletOrder(4));
        Assert.Equal(4, PdfPageTools.BookletOrder(5).Count);
    }

    [Fact]
    public async Task Redact_removes_the_word_from_the_text_layer()
    {
        var output = (await Run("pdf-redact", [Sample(2)], ("words", "Page 1"), ("emails", "true"), ("dpi", "100"))).Files[0];
        using var doc = PdfDocument.Open(output);
        Assert.Equal(2, doc.NumberOfPages);
        var all = string.Join(" ", doc.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
        Assert.DoesNotContain("example.com", all);
    }

    [Fact]
    public async Task Info_tools()
    {
        var pdf = Sample(3);
        Assert.Contains("3 pages", (await Run("pdf-page-counter", [pdf])).Text);
        Assert.Contains("200", (await Run("pdf-page-dimensions", [pdf])).Text);
        Assert.Contains("Page 2", (await Run("pdf-to-text", [pdf])).Text);
        Assert.False(string.IsNullOrWhiteSpace((await Run("pdf-inspector", [pdf])).Text));
        var images = (await Run("pdf-to-png", [pdf], ("pages", "1"), ("dpi", "72"))).Files;
        using var bmp = SKBitmap.Decode(images[0]);
        Assert.Equal(200, bmp.Width);
    }

    [Fact]
    public async Task Text_and_markdown_become_pdfs()
    {
        var md = "# Notes\n\n- first item\n- second item\n\nSome **bold** text.\n";
        var result = await _catalog.Get("markdown-to-pdf").RunAsync(new ToolRequest(md, null, new Dictionary<string, string> { ["title"] = "My Notes" }, _dir));
        Assert.Equal("my-notes.pdf", Path.GetFileName(result.Files[0]));
        var text = string.Join(" ", PageTexts(result.Files[0]));
        Assert.Contains("Notes", text);
        Assert.Contains("second", text);

        var many = string.Join("\n", Enumerable.Range(1, 200).Select(i => $"Line {i}"));
        var plain = await _catalog.Get("text-to-pdf").RunAsync(new ToolRequest(many, null, null, _dir));
        Assert.True(PageTexts(plain.Files[0]).Count > 1);
    }

    [Fact]
    public async Task Every_file_tool_runs_or_explains_itself()
    {
        var pdf = Sample(2);
        foreach (var tool in _catalog.All.Where(t => t.Category == PdfPageTools.Category && t.Input is ToolInput.File or ToolInput.Files))
        {
            try
            {
                var result = await tool.RunAsync(new ToolRequest(null, [pdf], null, Path.Combine(_dir, tool.Id)));
                Assert.True(result.Text is not null || result.Files.Count > 0 || tool.Id is "pdf-images" or "pdf-attachments", tool.Id);
            }
            catch (ToolException) { } // needs a setting or another file: shown to the user as a message
            catch (Exception e) { Assert.Fail($"{tool.Id}: {e}"); }
        }
    }
}
