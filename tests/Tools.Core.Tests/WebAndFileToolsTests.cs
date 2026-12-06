using System.IO.Compression;
using System.Text.Json.Nodes;
using Tools.Core.Toolkit;
using Tools.Engines;
using Tools.Engines.Toolkit;
using Xunit;

namespace Tools.Core.Tests;

public class WebAndFileToolsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-web").FullName;
    private readonly ToolCatalog _catalog = EngineRegistry.CreateTools();
    public void Dispose() => Temp.Delete(_dir);

    private Task<ToolResult> Run(string id, string? text = null, IReadOnlyList<string>? files = null, params (string Key, string Value)[] values) =>
        _catalog.Get(id).RunAsync(new ToolRequest(text, files, values.ToDictionary(v => v.Key, v => v.Value), _dir));

    private string Write(string name, string content)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    /// <summary>JellyKit tools that are still to come, need the app's screens, or need an engine this backend cannot carry.</summary>
    private static readonly HashSet<string> NotInBackend =
    [
        // screens and live tools: the UI will own these
        "browser-info", "browser-mockup", "code-to-image", "countdown-timer", "css-blob-generator", "css-button-generator", "css-noise-generator",
        "css-pattern-generator", "css-playground", "csv-chart", "csv-studio", "font-inspector", "font-pairing", "html-playground", "http-client",
        "image-transform", "image-viewer", "javascript-playground", "json-studio", "json-viewer", "keyboard-tester", "laptop-mockup", "latex-editor",
        "macos-window-frame", "markdown-editor", "mesh-gradient-generator", "metronome", "neo-brutalism-generator", "noise-texture-generator",
        "og-image-maker", "pattern-generator", "background-generator", "pdf-annotate", "pdf-editor", "pdf-presentation", "pdf-studio", "pdf-viewer",
        "phone-mockup", "photo-editor", "pixel-art-maker", "pomodoro-timer", "screen-recorder", "screenshot-studio", "signature-extractor",
        "social-image-maker", "stopwatch", "timer", "voice-recorder", "webcam-photo", "webcam-recorder", "windows-window-frame", "batch-images",
        // need LibreOffice, an AI model or an SVG renderer
        "docx-to-pdf", "html-to-pdf", "pptx-to-pdf", "remove-background", "svg-to-png", "svg-inspector", "svg-optimizer", "svg-tools",
    ];

    [Fact]
    public void Every_jellykit_tool_is_here()
    {
        var slugs = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Data", "jellykit-tools.txt")).Select(l => l.Trim()).Where(l => l.Length > 0);
        var missing = slugs.Where(s => !NotInBackend.Contains(s) && _catalog.Find(s) is null).ToList();
        Assert.True(missing.Count == 0, "Missing: " + string.Join(" ", missing));
    }

    [Fact]
    public async Task Text_tools_in_the_new_groups_run()
    {
        var samples = new Dictionary<string, string>
        {
            ["color-tools"] = "#3B82F6", ["html-formatter"] = "<div><p>Hi <b>there</b></p></div>", ["html-minifier"] = "<div>\n  <p> Hi </p>\n</div>",
            ["css-formatter"] = "a{color:red}", ["css-minifier"] = "a { color: red; }", ["html-to-markdown"] = "<h1>Hi</h1>",
            ["markdown-to-html"] = "# Hi", ["markdown-preview"] = "# Hi", ["markdown-toc"] = "# A\n## B", ["markdown-formatter"] = "#A\n* x",
            ["json-schema"] = "{\"a\":1}", ["ascii-table"] = "a,b\n1,2", ["http-headers-reference"] = "cache", ["git-commands"] = "stash",
        };
        foreach (var tool in _catalog.All.Where(t => t.Category is ColorTools.Category or WebTools.Category || samples.ContainsKey(t.Id)))
        {
            var text = tool.Input == ToolInput.None ? null : samples.GetValueOrDefault(tool.Id, "x");
            var result = await tool.RunAsync(new ToolRequest(text, null, null, _dir));
            Assert.False(string.IsNullOrWhiteSpace(result.Text), tool.Id);
            Assert.DoesNotContain("NaN", result.Text);
        }
    }

    [Fact]
    public void Colours()
    {
        Assert.Equal("#3B82F6", Rgba.Parse("rgb(59, 130, 246)").Hex);
        Assert.Equal("#FF0000", Rgba.Parse("hsl(0, 100%, 50%)").Hex);
        Assert.Equal("#AABBCC", Rgba.Parse("#abc").Hex);
        Assert.Equal("#008080", Rgba.Parse("teal").Hex);
        Assert.Equal("rgba(0, 0, 0, 0.5)", Rgba.Parse("#00000080").Css);
        Assert.Equal(21, Rgba.Contrast(Rgba.Parse("#000"), Rgba.Parse("#fff")), 6);
        Assert.Equal(1, Rgba.Contrast(Rgba.Parse("#777"), Rgba.Parse("#777")), 6);
        var report = ColorTools.ContrastReport(Rgba.Parse("#999999"), Rgba.Parse("#FFFFFF"));
        Assert.Contains("AA normal text (4.5:1): fail", report);
        var fix = ColorTools.Fix(Rgba.Parse("#999999"), Rgba.Parse("#FFFFFF"), 4.5);
        Assert.True(Rgba.Contrast(fix, Rgba.Parse("#FFFFFF")) >= 4.5);
        Assert.Equal(11, ColorTools.Scale(Rgba.Parse("#3B82F6")).Count);
        Assert.Equal(Rgba.Parse("#3B82F6").Rotate(180).Hex, ColorTools.Palette(Rgba.Parse("#3B82F6"), "complementary", 0)[1].Hex);
        Assert.Throws<ToolException>(() => Rgba.Parse("not a colour"));
    }

    [Fact]
    public void Html_is_formatted_minified_and_turned_into_markdown()
    {
        const string html = "<!DOCTYPE html><html><head><title>T</title><style>a { color: red; }</style></head><body>" +
                            "<h1>Title</h1><p>Hello <b>bold</b> and <a href=\"https://x.com\">link</a>.</p>" +
                            "<ul><li>One<li>Two<ul><li>Inner</li></ul></ul><pre><code class=\"language-cs\">var x = 1 &lt; 2;</code></pre>" +
                            "<table><tr><th>A</th><th>B</th></tr><tr><td>1</td><td>2</td></tr></table><!-- note --></body></html>";
        var pretty = WebTools.FormatHtml(html);
        Assert.Contains("\n  <head>\n", pretty);
        Assert.Contains("<p>Hello <b>bold</b> and <a href=\"https://x.com\">link</a>.</p>", pretty);
        var mini = WebTools.MinifyHtml(pretty);
        Assert.DoesNotContain("note", mini);
        Assert.DoesNotContain("\n", mini);
        Assert.Contains("<style>a{color:red}</style>", mini);
        Assert.Contains("Hello <b>bold</b> and", mini);

        var md = WebTools.HtmlToMarkdown(html);
        Assert.Contains("# Title", md);
        Assert.Contains("Hello **bold** and [link](https://x.com).", md);
        Assert.Contains("- One\n- Two\n  - Inner", md);
        Assert.Contains("```cs\nvar x = 1 < 2;\n```", md);
        Assert.Contains("| A | B |\n| --- | --- |\n| 1 | 2 |", md);
        Assert.DoesNotContain("color", md);
    }

    [Fact]
    public void Css_and_markdown()
    {
        const string css = "/* c */ @media (max-width: 600px) { a:hover , b { color: red ; content: \"x;{}\" } } p{margin:0 auto !important;}";
        var mini = WebTools.MinifyCss(css);
        Assert.Equal("@media (max-width:600px){a:hover,b{color:red;content:\"x;{}\"}}p{margin:0 auto!important}", mini);
        var pretty = WebTools.FormatCss(mini);
        Assert.Equal("@media (max-width:600px) {\n  a:hover, b {\n    color: red;\n    content: \"x;{}\";\n  }\n}\n\np {\n  margin: 0 auto!important;\n}\n", pretty);

        Assert.Equal("- [Intro](#intro)\n  - [Set up & run](#set-up--run)\n- [Intro](#intro-1)", WebTools.Toc("# Intro\n## Set up & run\n```\n# not a heading\n```\n# Intro", 3, false));
        Assert.Contains("<h1 id=\"hi\">Hi</h1>", WebTools.MarkdownToHtml("# Hi", false, ""));
        Assert.Equal("# Title\n\n- a\n- b\n\ntext\n", WebTools.FormatMarkdown("#Title\n* a\n+ b\n\n\n\ntext", "-"));
        Assert.Equal("```\n* keep\n```\n", WebTools.FormatMarkdown("```\n* keep\n```", "-"));
    }

    [Fact]
    public void Json_schema_and_tables()
    {
        var schema = JsonNode.Parse(WebTools.JsonSchema("""{"name":"a","age":3,"tags":["x"],"items":[{"id":1,"price":2.5},{"id":2}]}""", true, "Thing"))!;
        Assert.Equal("object", (string?)schema["type"]);
        Assert.Equal("Thing", (string?)schema["title"]);
        Assert.Equal("integer", (string?)schema["properties"]!["age"]!["type"]);
        Assert.Equal("string", (string?)schema["properties"]!["tags"]!["items"]!["type"]);
        var item = schema["properties"]!["items"]!["items"]!;
        Assert.Equal("number", (string?)item["properties"]!["price"]!["type"]);
        Assert.Equal(new[] { "id" }, item["required"]!.AsArray().Select(x => (string)x!));
        Assert.Throws<ToolException>(() => WebTools.JsonSchema("{oops", true, ""));

        var rows = WebTools.ReadDelimited("name,qty\n\"Smith, J\",12\nAl,3");
        Assert.Equal("Smith, J", rows[1][0]);
        Assert.Equal("+----------+-----+\n| name     | qty |\n+----------+-----+\n| Smith, J |  12 |\n| Al       |   3 |\n+----------+-----+", WebTools.AsciiTable(rows, "ascii", true));
        Assert.StartsWith("| name     | qty |\n|----------|----:|", WebTools.AsciiTable(rows, "markdown", true));
        Assert.Equal(2, WebTools.ReadDelimited("| a | b |\n|---|---|\n| 1 | 2 |").Count);
    }

    [Fact]
    public async Task File_types_hex_and_inspection()
    {
        var png = Path.Combine(_dir, "pic.jpg");
        await File.WriteAllBytesAsync(png, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        Assert.Equal("png", FileTools.Detect(png).Extension);
        Assert.Contains("named .jpg but looks like .png", (await Run("file-type-detector", files: [png])).Text);
        Assert.Equal("json", FileTools.Detect(Write("a.txt", "{\"a\": [1, 2]}")).Extension);
        Assert.Equal("csv", FileTools.Detect(Write("b.dat", "a,b\n1,2\n3,4\n")).Extension);
        Assert.Equal("html", FileTools.Detect(Write("c", "<!DOCTYPE html><html></html>")).Extension);
        Assert.Equal("svg", FileTools.Detect(Write("d", "<svg xmlns=\"http://www.w3.org/2000/svg\"/>")).Extension);

        var zipPath = Path.Combine(_dir, "doc.bin");
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create)) zip.CreateEntry("word/document.xml");
        Assert.Equal("docx", FileTools.Detect(zipPath).Extension);

        Assert.Equal("00000000  41 42 43                                          |ABC|", FileTools.Hex("ABC"u8.ToArray(), 0));
        var hex = (await Run("hex-viewer", files: [png], values: [("length", "16")])).Text!;
        Assert.StartsWith("00000000  89 50 4E 47 0D 0A 1A 0A  00 00 00 0D 49 48 44 52  |.PNG........IHDR|", hex);
        var info = (await Run("file-inspector", files: [png])).Text!;
        Assert.Contains("Dimensions: 1 × 1 px", info);
        Assert.Contains("SHA-256: ", info);
        Assert.Equal("1.5 KB", FileTools.Size(1536));
        Assert.Equal("10 bytes", FileTools.Size(10));
    }

    [Fact]
    public async Task Folders_duplicates_renames_and_archives()
    {
        var folder = Path.Combine(_dir, "stuff");
        Write("stuff/a.txt", "same");
        Write("stuff/sub/b.txt", "same");
        Write("stuff/sub/c.md", "different, and longer");
        Write("stuff/empty.txt", "");

        var dupes = (await Run("duplicate-files", files: [folder])).Text!;
        Assert.Contains("1 sets of identical files", dupes);
        Assert.Contains("stuff/a.txt", dupes);
        Assert.Contains("stuff/sub/b.txt", dupes);

        var sizes = (await Run("file-size-analyzer", files: [folder])).Text!;
        Assert.StartsWith("4 files, 29 bytes", sizes);
        Assert.Contains("txt", sizes);

        var tree = (await Run("folder-inspector", files: [folder])).Text!;
        Assert.Contains("├── sub/ (25 bytes)", tree);
        Assert.EndsWith("4 files in 1 folders, 29 bytes", tree);

        var renamed = await Run("batch-rename", files: [Path.Combine(folder, "a.txt"), Path.Combine(folder, "sub", "c.md")],
            values: [("pattern", "note-{n}"), ("case", "upper")]);
        Assert.Equal(["NOTE-01.txt", "NOTE-02.md"], renamed.Files.Select(f => Path.GetFileName(f)));
        Assert.True(File.Exists(Path.Combine(folder, "a.txt")), "copy mode keeps the originals");

        var zip = (await Run("zip-create", files: [folder], values: [("name", "backup")])).Files[0];
        Assert.Equal("backup.zip", Path.GetFileName(zip));
        Assert.Contains("stuff/sub/c.md", (await Run("zip-browser", files: [zip])).Text);
        var extracted = await Run("zip-tool", files: [zip]);
        Assert.Contains(extracted.Files, f => f.Replace('\\', '/').EndsWith("stuff/sub/c.md", StringComparison.Ordinal));
        await Assert.ThrowsAsync<ToolException>(() => Run("zip-browser", files: [Path.Combine(folder, "a.txt")]));
    }

    [Fact]
    public async Task Pictures_become_a_pdf_and_change_format()
    {
        var png = Path.Combine(_dir, "pic.png");
        await File.WriteAllBytesAsync(png, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        var jpg = (await Run("png-to-jpg", files: [png])).Files[0];
        Assert.Equal("jpg", FileTools.Detect(jpg).Extension);
        var pdf = (await Run("images-to-pdf", files: [png, jpg])).Files[0];
        Assert.Equal("pdf", FileTools.Detect(pdf).Extension);
        Assert.Contains("2", (await Run("pdf-page-counter", files: [pdf])).Text);
    }

    [Fact]
    public async Task Business_documents_are_written_as_pdfs()
    {
        var lines = DocumentTools.Lines("Website design | 1 | 1,500\nHosting (12 months), 12, 10.50\nLogo\t250", "item");
        Assert.Equal(new double[] { 1500, 126, 250 }, lines.Select(l => l.Amount));
        var t = DocumentTools.Sum(lines, discountPct: 10, taxPct: 5, shipping: 20, paid: 100);
        Assert.Equal((1876, 187.6, 84.42, 1792.82, 1692.82), (t.Subtotal, t.Discount, t.Tax, t.Total, t.Due));
        Assert.Throws<ToolException>(() => DocumentTools.Lines("Thing | 1 | lots", "item"));

        foreach (var kind in DocumentTools.Kinds)
        {
            var text = kind.Columns switch
            {
                "hours" => "2026-12-01 | Design review | 2.5",
                "expense" => "2026-12-01 | Train ticket | Travel | 42.10",
                "ship" => "Blue mug | 4",
                _ => string.Join("\n", Enumerable.Range(1, 60).Select(i => $"Item {i} with a fairly long description that needs to wrap onto a second line | {i} | 9.99")),
            };
            var result = await Run(kind.Id, text, values: [("tax", "8"), ("notes", "Bank: 1234\\nThank you")]);
            Assert.Equal("pdf", FileTools.Detect(result.Files[0]).Extension);
            Assert.Contains("saved", result.Text);
        }
        var big = (await Run("invoice-generator", string.Join("\n", Enumerable.Range(1, 60).Select(i => $"Item {i} | 1 | 1")))).Files[0];
        Assert.Contains("2", (await Run("pdf-page-counter", files: [big])).Text);
        await Assert.ThrowsAsync<ToolException>(() => _catalog.Get("invoice-generator").RunAsync(new ToolRequest("x | 1 | 2")));
    }
}
