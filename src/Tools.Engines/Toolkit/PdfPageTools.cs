using System.Globalization;
using System.Text;
using PDFtoImage;
using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Core.Pdf;
using Tools.Core.Toolkit;
using PigDocument = UglyToad.PdfPig.PdfDocument;
using SharpDocument = PdfSharpCore.Pdf.PdfDocument;
using SharpPage = PdfSharpCore.Pdf.PdfPage;
using SharpRect = PdfSharpCore.Pdf.PdfRectangle;
using PdfReader = PdfSharpCore.Pdf.IO.PdfReader;
using OpenMode = PdfSharpCore.Pdf.IO.PdfDocumentOpenMode;
using XGraphics = PdfSharpCore.Drawing.XGraphics;
using XPdfForm = PdfSharpCore.Drawing.XPdfForm;
using XPageOptions = PdfSharpCore.Drawing.XGraphicsPdfPageOptions;
using SecurityLevel = PdfSharpCore.Pdf.Security.PdfDocumentSecurityLevel;

namespace Tools.Engines.Toolkit;

/// <summary>
/// PDF tools. Pages are copied, not redrawn, wherever possible (rotate, reorder, n-up, stamps), so text stays text.
/// Redact, flatten, grayscale and strong compression turn pages into pictures on purpose.
/// </summary>
public static class PdfPageTools
{
    public const string Category = "PDF";
    private const double MmToPt = 72 / 25.4;

    private static ToolParam Pages(string def = "") => new("pages", "Pages (e.g. 1-3,5; blank = all)", ParamType.Text, def);
    private static ToolParam Password() => new("password", "Password (if the PDF has one)");

    private static FileTool Each(string id, string name, string suffix, Action<SharpDocument, ToolArgs> edit, params ToolParam[] extra) =>
        new(id, name, Category, ToolInput.Files, (r, a, ct) => Task.Run(() =>
        {
            var outputs = new List<string>();
            foreach (var file in r.InputFiles)
            {
                ct.ThrowIfCancellationRequested();
                using var doc = Open(file, a.Text("password"), OpenMode.Modify);
                edit(doc, a);
                outputs.Add(Save(doc, file, r.OutputFolder, suffix));
            }
            return new ToolResult(null, outputs);
        }, ct), [.. extra, Password()]);

    /// <summary>Builds a new PDF from pages of the input, in the order <paramref name="pick"/> gives (0-based, repeats allowed).</summary>
    private static FileTool Pick(string id, string name, string suffix, Func<int, ToolArgs, IReadOnlyList<int>> pick, params ToolParam[] extra) =>
        new(id, name, Category, ToolInput.Files, (r, a, ct) => Task.Run(() =>
        {
            var outputs = new List<string>();
            foreach (var file in r.InputFiles)
            {
                ct.ThrowIfCancellationRequested();
                using var source = Open(file, a.Text("password"), OpenMode.Import);
                var order = pick(source.PageCount, a);
                if (order.Count == 0) throw new ToolException("That would leave no pages.");
                using var output = Assemble([(source, file, a.Text("password"))], order.Select(i => (0, i)).ToList());
                outputs.Add(Save(output, file, r.OutputFolder, suffix));
            }
            return new ToolResult(null, outputs);
        }, ct), [.. extra, Password()]);

    public static IEnumerable<ITool> All()
    {
        // Pages
        yield return Each("pdf-rotate", "Rotate PDF pages", "rotated", (d, a) =>
        {
            var degrees = a.Int("degrees");
            if (degrees % 90 != 0) throw new ToolException("Turn by 90, 180 or 270 degrees.");
            foreach (var i in Range(a.Text("pages"), d.PageCount)) d.Pages[i].Rotate = ((d.Pages[i].Rotate + degrees) % 360 + 360) % 360;
        }, new ToolParam("degrees", "Degrees (clockwise)", ParamType.Choice, "90", ["90", "180", "270", "-90"]), Pages());
        yield return Pick("pdf-delete-pages", "Delete PDF pages", "trimmed", (n, a) =>
        {
            if (a.Text("pages").Trim().Length == 0) throw new ToolException("Say which pages to delete.");
            var drop = Range(a.Text("pages"), n).ToHashSet();
            return Enumerable.Range(0, n).Where(i => !drop.Contains(i)).ToList();
        }, Pages());
        yield return Pick("pdf-extract", "Extract PDF pages", "pages", (n, a) => Range(a.Text("pages"), n), Pages("1"));
        yield return Pick("pdf-reorder", "Reorder PDF pages", "reordered", (n, a) => Order(a.Text("order"), n),
            new ToolParam("order", "New order (e.g. 3,1,2,4-6)"));
        yield return Pick("pdf-organizer", "Organize PDF pages", "organized", (n, a) => Order(a.Text("order"), n),
            new ToolParam("order", "Pages in the order to keep (e.g. 1,3-5,2)"));
        yield return Pick("pdf-reverse", "Reverse PDF pages", "reversed", (n, _) => Enumerable.Range(0, n).Reverse().ToList());
        yield return Pick("pdf-extract-odd-even", "Odd or even pages", "odd-even", (n, a) =>
            Enumerable.Range(0, n).Where(i => a.Choice("which") == "odd" ? i % 2 == 0 : i % 2 == 1).ToList(),
            new ToolParam("which", "Keep", ParamType.Choice, "odd", ["odd", "even"]));
        yield return Pick("pdf-duplicate", "Duplicate PDF pages", "duplicated", (n, a) =>
        {
            var copies = a.Int("copies");
            var chosen = Range(a.Text("pages"), n).ToHashSet();
            return Enumerable.Range(0, n).SelectMany(i => Enumerable.Repeat(i, chosen.Contains(i) ? copies + 1 : 1)).ToList();
        }, Pages(), new ToolParam("copies", "Extra copies", ParamType.Number, "1", Min: 1, Max: 100));
        yield return new FileTool("pdf-interleave", "Interleave two PDFs", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Interleave(r, a.Bool("reverseSecond")), ct),
            new ToolParam("reverseSecond", "Second file is in reverse order (scanned backs)", ParamType.Bool, "false"));
        yield return new FileTool("pdf-merge", "Merge PDFs", Category, ToolInput.Files, (r, _, ct) => Task.Run(() =>
        {
            if (r.InputFiles.Count < 2) throw new ToolException("Add two or more PDFs.");
            var path = SecurityTools.Output(r.InputFiles[0], r.OutputFolder, Path.GetFileNameWithoutExtension(r.InputFiles[0]) + "_merged.pdf");
            PdfTools.Merge(r.InputFiles, path, ct);
            return ToolResult.OfFiles(path);
        }, ct));
        yield return new FileTool("pdf-split", "Split PDF", Category, ToolInput.File, (r, a, ct) => Task.Run(() => Split(r.InputFiles[0], r.OutputFolder, a, ct), ct),
            new ToolParam("mode", "Split", ParamType.Choice, "every", ["every", "ranges", "each"]),
            new ToolParam("every", "Pages per part", ParamType.Number, "1", Min: 1, Max: 100000),
            new ToolParam("ranges", "Ranges, one part each (e.g. 1-3; 4-10; 11-)"));

        // Stamps
        var position = new ToolParam("position", "Position", ParamType.Choice, "bottom-center", ["bottom-center", "bottom-right", "bottom-left", "top-center", "top-right", "top-left"]);
        var size = new ToolParam("size", "Text size (pt)", ParamType.Number, "10", Min: 4, Max: 200);
        yield return Each("pdf-page-numbers", "Add page numbers", "numbered", (d, a) =>
        {
            var start = a.Int("start");
            var skip = a.Int("skipFirst");
            var total = d.PageCount - skip;
            Stamp(d, a, (i, _) => i < skip ? null : a.Text("format", "{n}").Replace("{n}", (start + i - skip).ToString(CultureInfo.InvariantCulture)).Replace("{total}", (total + start - 1).ToString(CultureInfo.InvariantCulture)));
        }, new ToolParam("format", "Format", ParamType.Text, "{n} / {total}"), new ToolParam("start", "First number", ParamType.Number, "1"),
            new ToolParam("skipFirst", "Skip first pages", ParamType.Number, "0", Min: 0), position, size, Margin());
        yield return Each("pdf-bates", "Bates numbering", "bates", (d, a) =>
        {
            var start = a.Int("start");
            var digits = a.Int("digits");
            Stamp(d, a, (i, _) => a.Text("prefix") + (start + i).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0') + a.Text("suffix"));
        }, new ToolParam("prefix", "Prefix", ParamType.Text, "DOC"), new ToolParam("suffix", "Suffix"), new ToolParam("start", "Start at", ParamType.Number, "1", Min: 0),
            new ToolParam("digits", "Digits", ParamType.Number, "6", Min: 1, Max: 12), position with { Default = "bottom-right" }, size, Margin());
        yield return Each("pdf-header-footer", "Header and footer", "header-footer", (d, a) =>
        {
            var date = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            string Fill(string t, int i) => t.Replace("{n}", (i + 1).ToString(CultureInfo.InvariantCulture)).Replace("{total}", d.PageCount.ToString(CultureInfo.InvariantCulture)).Replace("{date}", date);
            var header = a.Text("header");
            var footer = a.Text("footer");
            if (header.Length + footer.Length == 0) throw new ToolException("Type a header or a footer.");
            Stamp(d, a, (i, _) => header.Length == 0 ? null : Fill(header, i), "top-center");
            Stamp(d, a, (i, _) => footer.Length == 0 ? null : Fill(footer, i), "bottom-center");
        }, new ToolParam("header", "Header ({n}, {total}, {date})"), new ToolParam("footer", "Footer", ParamType.Text, "Page {n} of {total}"), size, Margin());
        yield return Each("pdf-add-date", "Stamp a date", "dated", (d, a) =>
        {
            string text;
            try { text = a.Text("prefix") + DateTime.Now.ToString(a.Text("format", "yyyy-MM-dd"), CultureInfo.InvariantCulture); }
            catch (FormatException) { throw new ToolException("That date format is not valid."); }
            Stamp(d, a, (i, _) => a.Bool("firstOnly") && i > 0 ? null : text);
        }, new ToolParam("format", "Date format", ParamType.Text, "yyyy-MM-dd"), new ToolParam("prefix", "Text before the date"),
            new ToolParam("firstOnly", "First page only", ParamType.Bool, "false"), position with { Default = "top-right" }, size, Margin());
        yield return Each("pdf-watermark", "PDF watermark", "watermarked", (d, a) => Watermark(d, a),
            new ToolParam("text", "Text", ParamType.Text, "CONFIDENTIAL"), new ToolParam("size", "Size (pt)", ParamType.Number, "60", Min: 6, Max: 400),
            new ToolParam("color", "Colour", ParamType.Text, "#FF0000"), new ToolParam("opacity", "Opacity (%)", ParamType.Number, "20", Min: 1, Max: 100),
            new ToolParam("angle", "Angle", ParamType.Number, "45", Min: -90, Max: 90), Pages());
        yield return new FileTool("pdf-sign", "Place a signature", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Sign(r, a), ct),
            new ToolParam("page", "Page (number or 'last')", ParamType.Text, "last"),
            new ToolParam("position", "Position", ParamType.Choice, "bottom-right", ["bottom-right", "bottom-left", "bottom-center", "top-right", "top-left"]),
            new ToolParam("width", "Width (% of page)", ParamType.Number, "25", Min: 2, Max: 100), Password());

        // Security
        yield return Each("pdf-protect", "Password-protect PDF", "protected", (d, a) => Protect(d, a.Text("userPassword"), a.Text("ownerPassword"), a),
            new ToolParam("userPassword", "Password to open"), new ToolParam("ownerPassword", "Owner password (blank = random)"),
            new ToolParam("allowPrint", "Allow printing", ParamType.Bool, "true"), new ToolParam("allowCopy", "Allow copying text", ParamType.Bool, "true"),
            new ToolParam("allowEdit", "Allow changes", ParamType.Bool, "false"));
        yield return Each("pdf-restrict", "Restrict PDF", "restricted", (d, a) => Protect(d, "", a.Text("ownerPassword"), a),
            new ToolParam("ownerPassword", "Owner password"), new ToolParam("allowPrint", "Allow printing", ParamType.Bool, "false"),
            new ToolParam("allowCopy", "Allow copying text", ParamType.Bool, "false"), new ToolParam("allowEdit", "Allow changes", ParamType.Bool, "false"));
        yield return Each("pdf-change-password", "Change PDF password", "repassword", (d, a) =>
        {
            if (a.Text("newPassword").Length == 0) throw new ToolException("Type the new password.");
            Protect(d, a.Text("newPassword"), "", a);
        }, new ToolParam("newPassword", "New password"), new ToolParam("allowPrint", "Allow printing", ParamType.Bool, "true"),
            new ToolParam("allowCopy", "Allow copying text", ParamType.Bool, "true"), new ToolParam("allowEdit", "Allow changes", ParamType.Bool, "false"));
        yield return Each("pdf-unlock", "Unlock PDF", "unlocked", (d, _) => d.SecuritySettings.DocumentSecurityLevel = SecurityLevel.None);
        yield return Each("pdf-remove-metadata", "Remove PDF metadata", "clean", (d, _) =>
        {
            var info = d.Info;
            info.Title = ""; info.Author = ""; info.Subject = ""; info.Keywords = ""; info.Creator = "";
            foreach (var key in info.Elements.Keys.ToList()) info.Elements.Remove(key);
            d.Internals.Catalog.Elements.Remove("/Metadata");
        });

        // Layout
        var sheet = new ToolParam("paper", "Paper", ParamType.Choice, "A4", ["A4", "Letter", "A3", "A5", "Legal"]);
        yield return new FileTool("pdf-n-up", "Pages per sheet", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Layout(r, a, "n-up", ct), ct),
            new ToolParam("perSheet", "Pages per sheet", ParamType.Choice, "2", ["2", "4", "6", "9"]), sheet, Password());
        yield return new FileTool("pdf-booklet", "Booklet", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Layout(r, a, "booklet", ct), ct), sheet, Password());
        yield return new FileTool("pdf-resize", "Resize PDF pages", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Layout(r, a, "resize", ct), ct),
            sheet, new ToolParam("orientation", "Orientation", ParamType.Choice, "auto", ["auto", "portrait", "landscape"]), Password());
        yield return new FileTool("pdf-margins", "Add margins", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Layout(r, a, "margins", ct), ct),
            new ToolParam("margin", "Margin (mm)", ParamType.Number, "15", Min: 0, Max: 200), Password());
        yield return Each("pdf-crop", "Crop PDF pages", "cropped", (d, a) =>
        {
            double l = a.Number("left") * MmToPt, t = a.Number("top") * MmToPt, rt = a.Number("right") * MmToPt, b = a.Number("bottom") * MmToPt;
            foreach (var i in Range(a.Text("pages"), d.PageCount))
            {
                var box = d.Pages[i].MediaBox;
                if (l + rt >= box.Width || t + b >= box.Height) throw new ToolException($"Those margins are larger than page {i + 1}.");
                d.Pages[i].CropBox = new SharpRect(new PdfSharpCore.Drawing.XRect(box.X1 + l, box.Y1 + b, box.Width - l - rt, box.Height - t - b));
            }
        }, new ToolParam("top", "Top (mm)", ParamType.Number, "10", Min: 0), new ToolParam("right", "Right (mm)", ParamType.Number, "10", Min: 0),
            new ToolParam("bottom", "Bottom (mm)", ParamType.Number, "10", Min: 0), new ToolParam("left", "Left (mm)", ParamType.Number, "10", Min: 0), Pages());

        // Redraw as pictures
        yield return new FileTool("pdf-compress", "Compress PDF", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Compress(r, a, ct), ct),
            new ToolParam("level", "Level", ParamType.Choice, "light", ["light", "strong", "extreme"]), Password());
        yield return new FileTool("pdf-color-space", "PDF to grayscale", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => RasterAll(r, a, "gray", a.Int("dpi"), 85, ct), ct),
            new ToolParam("dpi", "Quality (DPI)", ParamType.Number, "150", Min: 50, Max: 600));
        yield return new FileTool("pdf-flatten", "Flatten PDF", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => RasterAll(r, a, "flat", a.Int("dpi"), 90, ct), ct),
            new ToolParam("dpi", "Quality (DPI)", ParamType.Number, "200", Min: 50, Max: 600));
        yield return new FileTool("pdf-redact", "Redact PDF text", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => Redact(r, a, ct), ct),
            new ToolParam("words", "Words or phrases to black out (one per line or comma separated)"),
            new ToolParam("emails", "Also emails", ParamType.Bool, "false"), new ToolParam("dpi", "Quality (DPI)", ParamType.Number, "200", Min: 72, Max: 600));
        yield return new FileTool("pdf-delete-blank", "Remove blank pages", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => DeleteBlank(r, a, ct), ct),
            new ToolParam("tolerance", "Ink allowed (%)", ParamType.Number, "0.3", Min: 0, Max: 10), Password());

        // Pictures and text out
        yield return new FileTool("pdf-to-images", "PDF to images", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => ToImages(r, a.Choice("format"), a.Int("dpi"), a.Text("pages"), ct), ct),
            new ToolParam("format", "Format", ParamType.Choice, "png", ["png", "jpg", "webp"]), new ToolParam("dpi", "DPI", ParamType.Number, "150", Min: 36, Max: 600), Pages());
        foreach (var fmt in new[] { "png", "jpg", "webp" })
            yield return new FileTool($"pdf-to-{fmt}", $"PDF to {fmt.ToUpperInvariant()}", Category, ToolInput.Files, (r, a, ct) => Task.Run(() => ToImages(r, fmt, a.Int("dpi"), a.Text("pages"), ct), ct),
                new ToolParam("dpi", "DPI", ParamType.Number, "150", Min: 36, Max: 600), Pages());
        yield return new FileTool("pdf-screenshot", "PDF page screenshot", Category, ToolInput.File, (r, a, ct) => Task.Run(() => ToImages(r, "png", a.Int("dpi"), a.Text("page"), ct), ct),
            new ToolParam("page", "Page", ParamType.Text, "1"), new ToolParam("dpi", "DPI", ParamType.Number, "200", Min: 36, Max: 600));
        yield return new FileTool("pdf-to-text", "PDF to text", Category, ToolInput.File, (r, _, _) => Task.FromResult(ToolResult.OfText(PdfInfo.Text(r.InputFiles[0]))));
        yield return new FileTool("pdf-to-html", "PDF to HTML", Category, ToolInput.File, (r, _, _) =>
        {
            var path = SecurityTools.Output(r.InputFiles[0], r.OutputFolder, Path.GetFileNameWithoutExtension(r.InputFiles[0]) + ".html");
            File.WriteAllText(path, PdfInfo.Html(r.InputFiles[0]));
            return Task.FromResult(ToolResult.OfFiles(path));
        });
        yield return new FileTool("pdf-images", "Extract images from PDF", Category, ToolInput.File, (r, _, ct) => Task.Run(() => PdfInfo.Images(r.InputFiles[0], r.OutputFolder, ct), ct));
        yield return new FileTool("pdf-attachments", "Extract PDF attachments", Category, ToolInput.File, (r, _, _) => Task.FromResult(PdfInfo.Attachments(r.InputFiles[0], r.OutputFolder)));

        // Information
        yield return Info("pdf-page-counter", "Count PDF pages", PdfInfo.PageCounts);
        yield return Info("pdf-page-dimensions", "PDF page sizes", PdfInfo.Dimensions);
        yield return Info("pdf-word-counter", "PDF word count", PdfInfo.Words);
        yield return Info("pdf-fonts", "PDF fonts", PdfInfo.Fonts);
        yield return Info("pdf-inspector", "PDF inspector", PdfInfo.Inspect);
        yield return Info("pdf-structure", "PDF structure", PdfInfo.Structure);
        yield return Info("pdf-version", "PDF version", files => string.Join("\n", files.Select(f => { using var d = PigOpen(f); return $"{Path.GetFileName(f)}: PDF {d.Version.ToString("0.0", CultureInfo.InvariantCulture)}"; })));
        yield return Info("pdf-size-analyzer", "PDF size analyzer", PdfInfo.SizeReport);
        yield return new FileTool("pdf-compare", "Compare PDFs", Category, ToolInput.Files, (r, _, _) =>
        {
            if (r.InputFiles.Count != 2) throw new ToolException("Pick exactly two PDFs.");
            var a = PdfInfo.Text(r.InputFiles[0]);
            var b = PdfInfo.Text(r.InputFiles[1]);
            var head = $"{Path.GetFileName(r.InputFiles[0])}: {PdfTools.PageCount(r.InputFiles[0])} pages\n{Path.GetFileName(r.InputFiles[1])}: {PdfTools.PageCount(r.InputFiles[1])} pages\n\n";
            return Task.FromResult(ToolResult.OfText(head + Diff.Unified(a, b, false)));
        });

        // Make PDFs
        yield return new TextToPdfTool("text-to-pdf", "Text to PDF", markdown: false);
        yield return new TextToPdfTool("markdown-to-pdf", "Markdown to PDF", markdown: true);
    }

    private static ToolParam Margin() => new("margin", "Distance from edge (mm)", ParamType.Number, "10", Min: 0, Max: 100);

    private static FileTool Info(string id, string name, Func<IReadOnlyList<string>, string> report) =>
        new(id, name, Category, ToolInput.Files, (r, _, _) => Task.FromResult(ToolResult.OfText(report(r.InputFiles))));

    // ---------- open and save ----------

    public static SharpDocument Open(string path, string password, OpenMode mode)
    {
        try
        {
            if (password.Length == 0) return PdfReader.Open(path, mode);
            try { return PdfReader.Open(path, password, mode); }
            catch (Exception) when (mode == OpenMode.Modify)
            {
                // The password to open is enough to read the pages; PdfSharpCore only edits in place with the owner password.
                // Copy the pages into a fresh document instead, like any viewer that can print or save a copy.
                using var source = PdfReader.Open(path, password, OpenMode.Import);
                var copy = new SharpDocument();
                copy.Version = Math.Max(copy.Version, source.Version);
                for (var i = 0; i < source.PageCount; i++) copy.AddPage(source.Pages[i]);
                return copy;
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or ToolException))
        {
            var msg = e.Message.Contains("password", StringComparison.OrdinalIgnoreCase)
                ? (password.Length == 0 ? "This PDF needs a password." : "That password is not right.")
                : $"{Path.GetFileName(path)} could not be opened: {e.Message}";
            throw new ToolException(msg);
        }
    }

    internal static PigDocument PigOpen(string path)
    {
        try { return PigDocument.Open(path); }
        catch (Exception e) when (e is not OperationCanceledException) { throw new ToolException($"{Path.GetFileName(path)} could not be read: {e.Message}"); }
    }

    private static string Save(SharpDocument doc, string source, string? folder, string suffix)
    {
        var path = SecurityTools.Output(source, folder, $"{Path.GetFileNameWithoutExtension(source)}-{suffix}.pdf");
        doc.Options.CompressContentStreams = true;
        doc.Options.NoCompression = false;
        doc.Save(path);
        return path;
    }

    private static List<int> Range(string pages, int count)
    {
        try { return PageRange.Parse(pages, count).ToList(); }
        catch (FormatException e) { throw new ToolException(e.Message); }
    }

    /// <summary>"3,1,2,4-6" in that order; pages left out are dropped. Repeats are allowed.</summary>
    private static List<int> Order(string order, int count)
    {
        if (order.Trim().Length == 0) throw new ToolException("Type the new page order, e.g. 3,1,2.");
        return order.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).SelectMany(part => Range(part, count)).ToList();
    }

    /// <summary>Copies pages from several open documents into a new one. Each (source, page) pair is one output page.</summary>
    private static SharpDocument Assemble(IReadOnlyList<(SharpDocument Doc, string Path, string Password)> sources, IReadOnlyList<(int Source, int Page)> pages)
    {
        var output = new SharpDocument();
        var used = new HashSet<(int, int)>();
        var extra = new List<SharpDocument>();
        try
        {
            foreach (var (s, p) in pages)
            {
                var doc = sources[s].Doc;
                if (!used.Add((s, p)))
                {
                    // PDFsharp shares an imported page object; a fresh import gives the copy its own page.
                    doc = Open(sources[s].Path, sources[s].Password, OpenMode.Import);
                    extra.Add(doc);
                }
                output.AddPage(doc.Pages[p]);
            }
            return output;
        }
        finally { foreach (var e in extra) e.Dispose(); }
    }

    private static ToolResult Interleave(ToolRequest r, bool reverseSecond)
    {
        if (r.InputFiles.Count != 2) throw new ToolException("Pick exactly two PDFs: fronts first, then backs.");
        using var a = Open(r.InputFiles[0], "", OpenMode.Import);
        using var b = Open(r.InputFiles[1], "", OpenMode.Import);
        var order = new List<(int, int)>();
        for (var i = 0; i < Math.Max(a.PageCount, b.PageCount); i++)
        {
            if (i < a.PageCount) order.Add((0, i));
            if (i < b.PageCount) order.Add((1, reverseSecond ? b.PageCount - 1 - i : i));
        }
        using var output = Assemble([(a, r.InputFiles[0], ""), (b, r.InputFiles[1], "")], order);
        return ToolResult.OfFiles(Save(output, r.InputFiles[0], r.OutputFolder, "interleaved"));
    }

    private static ToolResult Split(string file, string? folder, ToolArgs a, CancellationToken ct)
    {
        var mode = a.Choice("mode");
        if (folder is not null) Directory.CreateDirectory(folder);
        if (mode == "every") return new ToolResult(null, PdfTools.Split(file, a.Int("every"), folder, ct));
        if (mode == "each") return new ToolResult(null, PdfTools.Split(file, 1, folder, ct));
        var parts = a.Text("ranges").Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) throw new ToolException("Type the ranges, e.g. 1-3; 4-10.");
        using var source = Open(file, "", OpenMode.Import);
        var outputs = new List<string>();
        var n = 1;
        foreach (var part in parts)
        {
            ct.ThrowIfCancellationRequested();
            using var output = Assemble([(source, file, "")], Range(part, source.PageCount).Select(i => (0, i)).ToList());
            var path = OutputPathResolver.Named(file, $"{Path.GetFileNameWithoutExtension(file)}_part{n++}", "pdf", folder);
            output.Save(path);
            outputs.Add(path);
        }
        return new ToolResult(null, outputs);
    }

    // ---------- stamps (drawn with Skia into an overlay PDF, then placed on each page) ----------

    /// <summary>Draws per-page overlays. <paramref name="draw"/> gets the page index, size in points, and a canvas.</summary>
    private static void Overlay(SharpDocument doc, IEnumerable<int> pages, Action<int, float, float, SKCanvas> draw)
    {
        var list = pages.ToList();
        if (list.Count == 0) return;
        var temp = Path.Combine(Path.GetTempPath(), $"tools-overlay-{Guid.NewGuid():N}.pdf");
        try
        {
            using (var stream = File.Create(temp))
            using (var skdoc = SKDocument.CreatePdf(stream))
            {
                foreach (var i in list)
                {
                    var page = doc.Pages[i];
                    float w = (float)page.Width.Point, h = (float)page.Height.Point;
                    using var canvas = skdoc.BeginPage(w, h);
                    draw(i, w, h, canvas);
                    skdoc.EndPage();
                }
                skdoc.Close();
            }
            using var form = XPdfForm.FromFile(temp);
            for (var k = 0; k < list.Count; k++)
            {
                form.PageNumber = k + 1;
                var page = doc.Pages[list[k]];
                using var gfx = XGraphics.FromPdfPage(page, XPageOptions.Append);
                gfx.DrawImage(form, 0, 0, page.Width.Point, page.Height.Point);
            }
        }
        finally { try { File.Delete(temp); } catch (IOException) { } }
    }

    private static void Stamp(SharpDocument doc, ToolArgs a, Func<int, int, string?> text, string? fixedPosition = null)
    {
        var position = fixedPosition ?? a.Choice("position");
        var size = (float)a.Number("size");
        var margin = (float)(a.Number("margin") * MmToPt);
        var texts = Enumerable.Range(0, doc.PageCount).Select(i => (i, t: text(i, doc.PageCount))).Where(x => !string.IsNullOrEmpty(x.t)).ToDictionary(x => x.i, x => x.t!);
        Overlay(doc, texts.Keys, (i, w, h, canvas) =>
        {
            using var font = new SKFont(SKTypeface.Default, size);
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            var t = texts[i];
            var tw = font.MeasureText(t);
            var x = position.EndsWith("left") ? margin : position.EndsWith("right") ? w - margin - tw : (w - tw) / 2;
            var y = position.StartsWith("top") ? margin - font.Metrics.Ascent : h - margin - font.Metrics.Descent;
            canvas.DrawText(t, x, y, font, paint);
        });
    }

    private static void Watermark(SharpDocument doc, ToolArgs a)
    {
        var text = a.Text("text");
        if (text.Trim().Length == 0) throw new ToolException("Type the watermark text.");
        var color = Img.ParseColor(a.Text("color"));
        var alpha = Img.Clamp(255 * a.Number("opacity") / 100);
        Overlay(doc, Range(a.Text("pages"), doc.PageCount), (_, w, h, canvas) =>
        {
            using var font = new SKFont(SKTypeface.FromFamilyName(null, SKFontStyle.Bold) ?? SKTypeface.Default, (float)a.Number("size"));
            var tw = font.MeasureText(text);
            var max = (float)Math.Sqrt(w * w + h * h) * 0.9f;
            if (tw > max) { font.Size *= max / tw; tw = font.MeasureText(text); }
            using var paint = new SKPaint { Color = color.WithAlpha(alpha), IsAntialias = true };
            canvas.Translate(w / 2, h / 2);
            canvas.RotateDegrees(-(float)a.Number("angle"));
            canvas.DrawText(text, -tw / 2, -(font.Metrics.Ascent + font.Metrics.Descent) / 2, font, paint);
        });
    }

    private static ToolResult Sign(ToolRequest r, ToolArgs a)
    {
        var pdf = r.InputFiles.FirstOrDefault(f => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) ?? throw new ToolException("Add the PDF.");
        var picture = r.InputFiles.FirstOrDefault(f => !f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) ?? throw new ToolException("Add the signature picture (PNG with a clear background works best).");
        using var signature = Img.Load(picture);
        using var doc = Open(pdf, a.Text("password"), OpenMode.Modify);
        var pageText = a.Text("page").Trim().ToLowerInvariant();
        int index;
        if (pageText is "last" or "") index = doc.PageCount - 1;
        else if (!int.TryParse(pageText, out var n) || n < 1 || n > doc.PageCount) throw new ToolException($"Page must be 1 to {doc.PageCount} or 'last'.");
        else index = n - 1;
        var position = a.Choice("position");
        Overlay(doc, [index], (_, w, h, canvas) =>
        {
            var sw = (float)(w * a.Number("width") / 100);
            var sh = sw * signature.Height / signature.Width;
            var margin = 36f;
            var x = position.EndsWith("left") ? margin : position.EndsWith("right") ? w - margin - sw : (w - sw) / 2;
            var y = position.StartsWith("top") ? margin : h - margin - sh;
            using var image = SKImage.FromBitmap(signature);
            canvas.DrawImage(image, new SKRect(x, y, x + sw, y + sh), new SKSamplingOptions(SKCubicResampler.Mitchell));
        });
        return ToolResult.OfFiles(Save(doc, pdf, r.OutputFolder, "signed"));
    }

    private static void Protect(SharpDocument doc, string user, string owner, ToolArgs a)
    {
        if (user.Length == 0 && owner.Length == 0 && a.Text("ownerPassword").Length == 0 && a.Text("userPassword").Length == 0 && a.Text("newPassword").Length == 0)
            throw new ToolException("Type a password.");
        var s = doc.SecuritySettings;
        s.DocumentSecurityLevel = SecurityLevel.Encrypted128Bit;
        s.UserPassword = user;
        s.OwnerPassword = owner.Length > 0 ? owner : Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
        s.PermitPrint = s.PermitFullQualityPrint = a.Bool("allowPrint");
        s.PermitExtractContent = s.PermitAccessibilityExtractContent = a.Bool("allowCopy");
        s.PermitModifyDocument = s.PermitAnnotations = s.PermitFormsFill = s.PermitAssembleDocument = a.Bool("allowEdit");
    }

    // ---------- layout ----------

    private static (double W, double H) Paper(string name) => name switch
    {
        "Letter" => (612, 792),
        "Legal" => (612, 1008),
        "A3" => (841.89, 1190.55),
        "A5" => (419.53, 595.28),
        _ => (595.28, 841.89),
    };

    private static ToolResult Layout(ToolRequest r, ToolArgs a, string mode, CancellationToken ct)
    {
        var outputs = new List<string>();
        foreach (var file in r.InputFiles)
        {
            ct.ThrowIfCancellationRequested();
            string path = file;
            var temp = (string?)null;
            if (a.Text("password").Length > 0)
            {
                // XPdfForm cannot read encrypted files: unlock a temporary copy first.
                temp = Path.Combine(Path.GetTempPath(), $"tools-unlocked-{Guid.NewGuid():N}.pdf");
                using var locked = Open(file, a.Text("password"), OpenMode.Modify);
                locked.SecuritySettings.DocumentSecurityLevel = SecurityLevel.None;
                locked.Save(temp);
                path = temp;
            }
            try
            {
                using var form = XPdfForm.FromFile(path);
                using var output = new SharpDocument();
                var count = form.PageCount;
                switch (mode)
                {
                    case "n-up": NUp(form, output, count, int.Parse(a.Choice("perSheet"), CultureInfo.InvariantCulture), Paper(a.Choice("paper"))); break;
                    case "booklet": Booklet(form, output, count, Paper(a.Choice("paper"))); break;
                    case "resize": Resize(form, output, count, Paper(a.Choice("paper")), a.Choice("orientation")); break;
                    default: Margins(form, output, count, a.Number("margin") * MmToPt); break;
                }
                outputs.Add(Save(output, file, r.OutputFolder, mode));
            }
            finally { if (temp != null) File.Delete(temp); }
        }
        return new ToolResult(null, outputs);
    }

    private static void Place(XGraphics gfx, XPdfForm form, int page, double x, double y, double w, double h)
    {
        form.PageNumber = page + 1;
        var scale = Math.Min(w / form.PointWidth, h / form.PointHeight);
        double dw = form.PointWidth * scale, dh = form.PointHeight * scale;
        gfx.DrawImage(form, x + (w - dw) / 2, y + (h - dh) / 2, dw, dh);
    }

    private static SharpPage AddPage(SharpDocument output, double w, double h)
    {
        var page = output.AddPage();
        page.Width = PdfSharpCore.Drawing.XUnit.FromPoint(w);
        page.Height = PdfSharpCore.Drawing.XUnit.FromPoint(h);
        return page;
    }

    private static void NUp(XPdfForm form, SharpDocument output, int count, int perSheet, (double W, double H) paper)
    {
        var (cols, rows) = perSheet switch { 2 => (2, 1), 4 => (2, 2), 6 => (3, 2), _ => (3, 3) };
        var landscape = perSheet is 2 or 6;
        var (pw, ph) = landscape ? (paper.H, paper.W) : paper;
        const double gap = 12;
        var cw = (pw - gap * (cols + 1)) / cols;
        var ch = (ph - gap * (rows + 1)) / rows;
        for (var start = 0; start < count; start += perSheet)
        {
            var page = AddPage(output, pw, ph);
            using var gfx = XGraphics.FromPdfPage(page);
            for (var k = 0; k < perSheet && start + k < count; k++)
                Place(gfx, form, start + k, gap + k % cols * (cw + gap), gap + k / cols * (ch + gap), cw, ch);
        }
    }

    /// <summary>Two pages per landscape sheet in saddle-stitch order: print double-sided, fold, staple.</summary>
    public static List<(int Left, int Right)> BookletOrder(int count)
    {
        var n = (count + 3) / 4 * 4;
        var sheets = new List<(int, int)>();
        for (var s = 0; s < n / 4; s++)
        {
            sheets.Add((n - 1 - 2 * s, 2 * s));
            sheets.Add((2 * s + 1, n - 2 - 2 * s));
        }
        return sheets;
    }

    private static void Booklet(XPdfForm form, SharpDocument output, int count, (double W, double H) paper)
    {
        var (pw, ph) = (paper.H, paper.W);
        foreach (var (left, right) in BookletOrder(count))
        {
            var page = AddPage(output, pw, ph);
            using var gfx = XGraphics.FromPdfPage(page);
            if (left < count) Place(gfx, form, left, 0, 0, pw / 2, ph);
            if (right < count) Place(gfx, form, right, pw / 2, 0, pw / 2, ph);
        }
    }

    private static void Resize(XPdfForm form, SharpDocument output, int count, (double W, double H) paper, string orientation)
    {
        for (var i = 0; i < count; i++)
        {
            form.PageNumber = i + 1;
            var landscape = orientation == "landscape" || orientation == "auto" && form.PointWidth > form.PointHeight;
            var (pw, ph) = landscape ? (paper.H, paper.W) : paper;
            var page = AddPage(output, pw, ph);
            using var gfx = XGraphics.FromPdfPage(page);
            Place(gfx, form, i, 0, 0, pw, ph);
        }
    }

    private static void Margins(XPdfForm form, SharpDocument output, int count, double margin)
    {
        for (var i = 0; i < count; i++)
        {
            form.PageNumber = i + 1;
            var page = AddPage(output, form.PointWidth + 2 * margin, form.PointHeight + 2 * margin);
            using var gfx = XGraphics.FromPdfPage(page);
            Place(gfx, form, i, margin, margin, form.PointWidth, form.PointHeight);
        }
    }

    // ---------- pages as pictures ----------

    public static SKBitmap Render(Stream pdf, int page, int dpi) =>
        Conversion.ToImage(pdf, page: page, leaveOpen: true, options: new RenderOptions(Dpi: dpi, WithAnnotations: true, WithFormFill: true, BackgroundColor: SKColors.White));

    /// <summary>Writes pictures as PDF pages at their real size. JPEG quality applies to the pictures inside.</summary>
    private static void PicturePdf(string output, IEnumerable<(SKBitmap Bitmap, int Dpi)> pages, int quality)
    {
        using var stream = File.Create(output);
        using var doc = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { EncodingQuality = quality, Producer = "Tools" });
        foreach (var (bitmap, dpi) in pages)
        {
            var scale = 72f / dpi;
            using var canvas = doc.BeginPage(bitmap.Width * scale, bitmap.Height * scale);
            canvas.Scale(scale);
            canvas.DrawBitmap(bitmap, 0, 0);
            doc.EndPage();
            bitmap.Dispose();
        }
        doc.Close();
    }

    private static IEnumerable<(SKBitmap, int)> Rendered(string file, int dpi, Func<SKBitmap, SKBitmap>? map, CancellationToken ct)
    {
        using var pdf = File.OpenRead(file);
        var count = PdfTools.PageCount(file);
        for (var i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var bitmap = Render(pdf, i, dpi);
            if (map != null) { var mapped = map(bitmap); bitmap.Dispose(); bitmap = mapped; }
            yield return (bitmap, dpi);
        }
    }

    private static ToolResult RasterAll(ToolRequest r, ToolArgs a, string mode, int dpi, int quality, CancellationToken ct)
    {
        var outputs = new List<string>();
        foreach (var file in r.InputFiles)
        {
            var path = SecurityTools.Output(file, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(file)}-{(mode == "gray" ? "grayscale" : "flat")}.pdf");
            Func<SKBitmap, SKBitmap>? map = mode == "gray" ? b => Img.Map(b, c => { var y = Img.Luma(c); return new SKColor(y, y, y, 255); }) : null;
            PicturePdf(path, Rendered(file, dpi, map, ct), quality);
            outputs.Add(path);
        }
        return new ToolResult(null, outputs);
    }

    private static ToolResult Compress(ToolRequest r, ToolArgs a, CancellationToken ct)
    {
        var outputs = new List<string>();
        var report = new StringBuilder();
        foreach (var file in r.InputFiles)
        {
            ct.ThrowIfCancellationRequested();
            var path = SecurityTools.Output(file, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(file)}-compressed.pdf");
            switch (a.Choice("level"))
            {
                case "light":
                    using (var doc = Open(file, a.Text("password"), OpenMode.Modify))
                    {
                        doc.Options.CompressContentStreams = true;
                        doc.Options.NoCompression = false;
                        doc.Options.UseFlateDecoderForJpegImages = PdfSharpCore.Pdf.PdfUseFlateDecoderForJpegImages.Automatic;
                        doc.Save(path);
                    }
                    break;
                case "strong": PicturePdf(path, Rendered(file, 120, null, ct), 60); break;
                default: PicturePdf(path, Rendered(file, 90, null, ct), 40); break;
            }
            long before = new FileInfo(file).Length, after = new FileInfo(path).Length;
            if (after >= before && a.Choice("level") == "light")
            {
                File.Copy(file, path, overwrite: true);
                report.AppendLine($"{Path.GetFileName(file)}: already compact ({before / 1024.0:0.#} KB). Try Strong (pages become pictures).");
            }
            else report.AppendLine($"{Path.GetFileName(file)}: {before / 1024.0:0.#} KB -> {after / 1024.0:0.#} KB ({100 - after * 100.0 / Math.Max(1, before):0}% smaller)");
            outputs.Add(path);
        }
        return new ToolResult(report.ToString().TrimEnd(), outputs);
    }

    private static ToolResult Redact(ToolRequest r, ToolArgs a, CancellationToken ct)
    {
        var terms = a.Text("words").Split([',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (terms.Count == 0 && !a.Bool("emails")) throw new ToolException("Type the words to black out.");
        var dpi = a.Int("dpi");
        var outputs = new List<string>();
        var report = new StringBuilder();
        foreach (var file in r.InputFiles)
        {
            // Find the boxes with PdfPig (PDF points, origin bottom-left).
            var boxes = new Dictionary<int, List<SKRect>>();
            using (var pig = PigOpen(file))
            {
                foreach (var page in pig.GetPages())
                {
                    ct.ThrowIfCancellationRequested();
                    var words = page.GetWords().ToList();
                    var hits = new List<SKRect>();
                    for (var i = 0; i < words.Count; i++)
                    {
                        foreach (var term in terms)
                        {
                            var parts = term.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                            if (i + parts.Length > words.Count) continue;
                            if (!parts.Select((p, k) => string.Equals(Trim(words[i + k].Text), Trim(p), StringComparison.OrdinalIgnoreCase)).All(x => x)) continue;
                            for (var k = 0; k < parts.Length; k++) hits.Add(ToRect(words[i + k].BoundingBox, page.Height));
                        }
                        if (a.Bool("emails") && System.Text.RegularExpressions.Regex.IsMatch(words[i].Text, @"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$")) hits.Add(ToRect(words[i].BoundingBox, page.Height));
                    }
                    if (hits.Count > 0) boxes[page.Number - 1] = hits;
                }
            }
            report.AppendLine($"{Path.GetFileName(file)}: {boxes.Values.Sum(b => b.Count)} words blacked out on {boxes.Count} pages.");
            var path = SecurityTools.Output(file, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(file)}-redacted.pdf");
            if (boxes.Count == 0) { File.Copy(file, path); outputs.Add(path); continue; }

            // Pages with hits become pictures with black boxes; the others are kept as they are.
            var temp = Path.Combine(Path.GetTempPath(), $"tools-redact-{Guid.NewGuid():N}.pdf");
            try
            {
                var keys = boxes.Keys.Order().ToList();
                using (var pdf = File.OpenRead(file))
                    PicturePdf(temp, keys.Select(k =>
                    {
                        var bitmap = Render(pdf, k, dpi);
                        using var canvas = new SKCanvas(bitmap);
                        using var black = new SKPaint { Color = SKColors.Black };
                        var s = dpi / 72f;
                        foreach (var box in boxes[k]) canvas.DrawRect(new SKRect(box.Left * s - 1, box.Top * s - 1, box.Right * s + 1, box.Bottom * s + 1), black);
                        return (bitmap, dpi);
                    }), 92);
                using var original = Open(file, "", OpenMode.Import);
                using var pictures = Open(temp, "", OpenMode.Import);
                using var output = new SharpDocument();
                for (var i = 0; i < original.PageCount; i++)
                    output.AddPage(boxes.ContainsKey(i) ? pictures.Pages[keys.IndexOf(i)] : original.Pages[i]);
                output.Save(path);
            }
            finally { File.Delete(temp); }
            outputs.Add(path);
        }
        return new ToolResult(report.ToString().TrimEnd(), outputs);

        static string Trim(string s) => s.Trim('.', ',', ';', ':', '!', '?', '"', '\'', '(', ')', '[', ']');
        static SKRect ToRect(UglyToad.PdfPig.Core.PdfRectangle b, double pageHeight) =>
            new((float)b.Left, (float)(pageHeight - b.Top), (float)b.Right, (float)(pageHeight - b.Bottom));
    }

    private static ToolResult DeleteBlank(ToolRequest r, ToolArgs a, CancellationToken ct)
    {
        var outputs = new List<string>();
        var report = new StringBuilder();
        var tolerance = a.Number("tolerance") / 100;
        foreach (var file in r.InputFiles)
        {
            var blank = new HashSet<int>();
            using (var pig = PigOpen(file))
            using (var pdf = File.OpenRead(file))
            {
                foreach (var page in pig.GetPages())
                {
                    ct.ThrowIfCancellationRequested();
                    if (page.Letters.Any(l => !string.IsNullOrWhiteSpace(l.Value))) continue;
                    using var bitmap = Render(pdf, page.Number - 1, 40);
                    var ink = bitmap.Pixels.Count(c => Math.Min(c.Red, Math.Min(c.Green, c.Blue)) < 230);
                    if (ink <= bitmap.Width * bitmap.Height * tolerance) blank.Add(page.Number - 1);
                }
            }
            using var source = Open(file, a.Text("password"), OpenMode.Import);
            var keep = Enumerable.Range(0, source.PageCount).Where(i => !blank.Contains(i)).ToList();
            if (keep.Count == 0) throw new ToolException($"Every page of {Path.GetFileName(file)} looks blank.");
            using var output = Assemble([(source, file, a.Text("password"))], keep.Select(i => (0, i)).ToList());
            outputs.Add(Save(output, file, r.OutputFolder, "no-blanks"));
            report.AppendLine(blank.Count == 0 ? $"{Path.GetFileName(file)}: no blank pages." : $"{Path.GetFileName(file)}: removed pages {string.Join(", ", blank.Order().Select(i => i + 1))}.");
        }
        return new ToolResult(report.ToString().TrimEnd(), outputs);
    }

    private static ToolResult ToImages(ToolRequest r, string format, int dpi, string pages, CancellationToken ct)
    {
        var outputs = new List<string>();
        foreach (var file in r.InputFiles)
        {
            var count = PdfTools.PageCount(file);
            var chosen = Range(pages, count);
            var digits = count.ToString(CultureInfo.InvariantCulture).Length;
            using var pdf = File.OpenRead(file);
            foreach (var i in chosen)
            {
                ct.ThrowIfCancellationRequested();
                using var bitmap = Render(pdf, i, dpi);
                var name = $"{Path.GetFileNameWithoutExtension(file)}-{(i + 1).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')}.{format}";
                var path = SecurityTools.Output(file, r.OutputFolder, name);
                File.WriteAllBytes(path, Img.Encode(bitmap, format, 90));
                outputs.Add(path);
            }
        }
        return new ToolResult(null, outputs);
    }
}

/// <summary>Read-only PDF facts with PdfPig.</summary>
public static class PdfInfo
{
    private static string Name(string f) => Path.GetFileName(f);

    public static string Text(string file)
    {
        using var d = PdfPageTools.PigOpen(file);
        return string.Join("\n\n", d.GetPages().Select(p => UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(p)));
    }

    public static string Html(string file)
    {
        using var d = PdfPageTools.PigOpen(file);
        var sb = new StringBuilder("<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><title>")
            .Append(System.Net.WebUtility.HtmlEncode(d.Information.Title ?? Path.GetFileNameWithoutExtension(file)))
            .Append("</title><style>body{font-family:system-ui,sans-serif;max-width:50em;margin:2em auto;line-height:1.5}section{border-bottom:1px solid #ddd;padding:1em 0}</style></head><body>\n");
        foreach (var page in d.GetPages())
        {
            sb.Append($"<section id=\"page-{page.Number}\">\n");
            var text = UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor.ContentOrderTextExtractor.GetText(page);
            foreach (var para in System.Text.RegularExpressions.Regex.Split(text, @"\n\s*\n").Where(p => p.Trim().Length > 0))
                sb.Append("<p>").Append(System.Net.WebUtility.HtmlEncode(para.Trim()).Replace("\n", "<br>")).Append("</p>\n");
            sb.Append("</section>\n");
        }
        return sb.Append("</body></html>\n").ToString();
    }

    public static string PageCounts(IReadOnlyList<string> files)
    {
        var counts = files.Select(f => (f, n: PdfTools.PageCount(f))).ToList();
        return string.Join("\n", counts.Select(c => $"{Name(c.f)}: {c.n} pages")) + (files.Count > 1 ? $"\nTotal: {counts.Sum(c => c.n)} pages" : "");
    }

    private static string PaperName(double w, double h)
    {
        var (a, b) = (Math.Min(w, h), Math.Max(w, h));
        foreach (var (name, pw, ph) in new[] { ("A4", 595.28, 841.89), ("Letter", 612.0, 792.0), ("Legal", 612.0, 1008.0), ("A3", 841.89, 1190.55), ("A5", 419.53, 595.28), ("Tabloid", 792.0, 1224.0) })
            if (Math.Abs(a - pw) < 3 && Math.Abs(b - ph) < 3) return $" ({name} {(w > h ? "landscape" : "portrait")})";
        return "";
    }

    public static string Dimensions(IReadOnlyList<string> files)
    {
        var sb = new StringBuilder();
        foreach (var f in files)
        {
            using var d = PdfPageTools.PigOpen(f);
            sb.AppendLine(Name(f));
            var groups = d.GetPages().Select(p => (p.Number, W: Math.Round(p.Width, 1), H: Math.Round(p.Height, 1))).ToList();
            foreach (var run in Runs(groups))
                sb.AppendLine(FormattableString.Invariant($"  Pages {run.First}-{run.Last}: {run.W} x {run.H} pt = {run.W / 72 * 25.4:0} x {run.H / 72 * 25.4:0} mm = {run.W / 72:0.##} x {run.H / 72:0.##} in{PaperName(run.W, run.H)}").Replace($"Pages {run.First}-{run.First}:", $"Page {run.First}:"));
        }
        return sb.ToString().TrimEnd();
    }

    private static IEnumerable<(int First, int Last, double W, double H)> Runs(List<(int Number, double W, double H)> pages)
    {
        for (var i = 0; i < pages.Count;)
        {
            var j = i;
            while (j + 1 < pages.Count && pages[j + 1].W == pages[i].W && pages[j + 1].H == pages[i].H) j++;
            yield return (pages[i].Number, pages[j].Number, pages[i].W, pages[i].H);
            i = j + 1;
        }
    }

    public static string Words(IReadOnlyList<string> files) => string.Join("\n\n", files.Select(f =>
    {
        var text = Text(f);
        return Name(f) + "\n" + TextTools.Stats(text).Report();
    }));

    public static string Fonts(IReadOnlyList<string> files) => string.Join("\n\n", files.Select(f =>
    {
        using var d = PdfPageTools.PigOpen(f);
        var fonts = d.GetPages().SelectMany(p => p.Letters.Select(l => (Font: l.FontName ?? "(unnamed)", p.Number)))
            .GroupBy(x => x.Font).Select(g => $"  {g.Key}{(g.Key.Length > 7 && g.Key[6] == '+' ? " (subset)" : "")}: pages {string.Join(", ", g.Select(x => x.Number).Distinct().Take(20))}");
        var list = fonts.ToList();
        return Name(f) + "\n" + (list.Count == 0 ? "  No text, so no fonts in use." : string.Join("\n", list));
    }));

    public static string Inspect(IReadOnlyList<string> files) => string.Join("\n\n", files.Select(f =>
    {
        using var d = PdfPageTools.PigOpen(f);
        var i = d.Information;
        var sb = new StringBuilder(Name(f)).AppendLine();
        sb.AppendLine($"  PDF version: {d.Version.ToString("0.0", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"  Pages: {d.NumberOfPages}");
        sb.AppendLine($"  File size: {new FileInfo(f).Length / 1024.0:0.#} KB");
        sb.AppendLine($"  Encrypted: {(d.IsEncrypted ? "yes" : "no")}");
        foreach (var (label, value) in new[] { ("Title", i.Title), ("Author", i.Author), ("Subject", i.Subject), ("Keywords", i.Keywords), ("Creator", i.Creator), ("Producer", i.Producer), ("Created", i.CreationDate), ("Modified", i.ModifiedDate) })
            if (!string.IsNullOrWhiteSpace(value)) sb.AppendLine($"  {label}: {value}");
        var hasText = d.GetPages().Any(p => p.Letters.Count > 0);
        sb.AppendLine($"  Text layer: {(hasText ? "yes" : "no (scanned or pictures only)")}");
        if (d.TryGetBookmarks(out var bookmarks)) sb.AppendLine($"  Bookmarks: {bookmarks.GetNodes().Count()}");
        if (d.Advanced.TryGetEmbeddedFiles(out var embedded) && embedded.Count > 0) sb.AppendLine($"  Attachments: {embedded.Count}");
        return sb.ToString().TrimEnd();
    }));

    public static string Structure(IReadOnlyList<string> files) => string.Join("\n\n", files.Select(f =>
    {
        using var d = PdfPageTools.PigOpen(f);
        var sb = new StringBuilder(Name(f)).AppendLine();
        if (d.TryGetBookmarks(out var bookmarks))
        {
            sb.AppendLine("Bookmarks:");
            foreach (var node in bookmarks.GetNodes())
                sb.AppendLine(new string(' ', 2 + node.Level * 2) + node.Title + (node is UglyToad.PdfPig.Outline.DocumentBookmarkNode db ? $"  (page {db.PageNumber})" : ""));
        }
        else sb.AppendLine("No bookmarks.");
        sb.AppendLine("Pages:");
        foreach (var p in d.GetPages())
            sb.AppendLine(FormattableString.Invariant($"  {p.Number}: {p.Width:0} x {p.Height:0} pt, {p.Letters.Count} characters, {p.GetImages().Count()} images{(p.Rotation.Value != 0 ? $", turned {p.Rotation.Value}°" : "")}"));
        return sb.ToString().TrimEnd();
    }));

    public static string SizeReport(IReadOnlyList<string> files) => string.Join("\n\n", files.Select(f =>
    {
        using var d = PdfPageTools.PigOpen(f);
        var total = new FileInfo(f).Length;
        long images = 0;
        var count = 0;
        var perPage = new List<(int Page, long Bytes)>();
        foreach (var p in d.GetPages())
        {
            long pageBytes = 0;
            foreach (var img in p.GetImages()) { pageBytes += img.RawBytes.ToArray().LongLength; count++; }
            images += pageBytes;
            perPage.Add((p.Number, pageBytes));
        }
        var sb = new StringBuilder(Name(f)).AppendLine();
        sb.AppendLine($"  File: {total / 1024.0:0.#} KB, {d.NumberOfPages} pages");
        sb.AppendLine($"  Pictures: {count}, about {images / 1024.0:0.#} KB ({images * 100.0 / Math.Max(1, total):0}% of the file)");
        sb.AppendLine($"  Everything else (text, fonts, structure): about {Math.Max(0, total - images) / 1024.0:0.#} KB");
        var heavy = perPage.Where(x => x.Bytes > 0).OrderByDescending(x => x.Bytes).Take(5).ToList();
        if (heavy.Count > 0) sb.AppendLine("  Heaviest pages: " + string.Join(", ", heavy.Select(h => $"{h.Page} ({h.Bytes / 1024.0:0} KB)")));
        if (images > total * 0.6) sb.AppendLine("  Tip: most of the size is pictures. Compress with the Strong level.");
        return sb.ToString().TrimEnd();
    }));

    public static ToolResult Images(string file, string? folder, CancellationToken ct)
    {
        using var d = PdfPageTools.PigOpen(file);
        var outputs = new List<string>();
        var stem = Path.GetFileNameWithoutExtension(file);
        foreach (var p in d.GetPages())
        {
            var n = 0;
            foreach (var img in p.GetImages())
            {
                ct.ThrowIfCancellationRequested();
                n++;
                byte[] bytes;
                string ext;
                if (img.TryGetPng(out var png)) { bytes = png; ext = "png"; }
                else
                {
                    bytes = img.RawBytes.ToArray();
                    ext = bytes.Length > 2 && bytes[0] == 0xFF && bytes[1] == 0xD8 ? "jpg" : bytes.Length > 4 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0x0C ? "jp2" : "bin";
                    if (ext == "bin") continue;
                }
                var path = SecurityTools.Output(file, folder, $"{stem}-p{p.Number}-{n}.{ext}");
                File.WriteAllBytes(path, bytes);
                outputs.Add(path);
            }
        }
        return new ToolResult(outputs.Count == 0 ? "No pictures that can be saved as they are." : $"{outputs.Count} pictures saved.", outputs);
    }

    public static ToolResult Attachments(string file, string? folder)
    {
        using var d = PdfPageTools.PigOpen(file);
        if (!d.Advanced.TryGetEmbeddedFiles(out var files) || files.Count == 0) return ToolResult.OfText("This PDF has no attachments.");
        var outputs = new List<string>();
        foreach (var e in files)
        {
            var name = Path.GetFileName(e.Name ?? e.FileSpecification ?? "attachment");
            if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) name = "attachment.bin";
            var path = SecurityTools.Output(file, folder, name);
            File.WriteAllBytes(path, e.Bytes.ToArray());
            outputs.Add(path);
        }
        return new ToolResult($"{outputs.Count} attachments saved.", outputs);
    }
}

/// <summary>Plain text or Markdown laid out on A4 pages with Skia, using the system's fonts (any language).</summary>
public sealed class TextToPdfTool(string id, string name, bool markdown) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => PdfPageTools.Category;
    public ToolInput Input => ToolInput.Text;
    public IReadOnlyList<ToolParam> Params { get; } =
    [
        new("title", "File name", ParamType.Text, "document"),
        new("size", "Text size (pt)", ParamType.Number, "11", Min: 6, Max: 36),
        new("paper", "Paper", ParamType.Choice, "A4", ["A4", "Letter"]),
    ];

    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default)
    {
        var folder = request.OutputFolder ?? throw new ToolException("Choose a folder to save into.");
        var a = new ToolArgs(Params, request.Values);
        var text = request.Text ?? "";
        if (text.Trim().Length == 0) throw new ToolException("Type or paste the text first.");
        Directory.CreateDirectory(folder);
        var fileName = TextTools.Slug(a.Text("title", "document"));
        var path = OutputPathResolver.Named(Path.Combine(folder, "x"), fileName.Length == 0 ? "document" : fileName, "pdf", folder);
        return Task.Run(() =>
        {
            var (pw, ph) = a.Choice("paper") == "Letter" ? (612f, 792f) : (595.28f, 841.89f);
            Layout(text, path, pw, ph, (float)a.Number("size"), markdown, cancellationToken);
            return ToolResult.OfFiles(path);
        }, cancellationToken);
    }

    private sealed record Block(string Text, float Size, bool Bold, bool Mono, float Indent, float SpaceBefore, string? Bullet);

    private static IEnumerable<Block> Blocks(string text, float size, bool markdown)
    {
        var lines = TextTools.SplitLines(text);
        if (!markdown)
        {
            foreach (var l in lines) yield return new Block(l, size, false, false, 0, 0, null);
            yield break;
        }
        var inCode = false;
        var paragraph = new List<string>();
        foreach (var raw in lines.Append(""))
        {
            if (raw.TrimStart().StartsWith("```")) { inCode = !inCode; continue; }
            if (inCode) { yield return new Block(raw, size * 0.9f, false, true, 12, 0, null); continue; }
            var line = raw.TrimEnd();
            var heading = System.Text.RegularExpressions.Regex.Match(line, @"^(#{1,6})\s+(.*)$");
            var bullet = System.Text.RegularExpressions.Regex.Match(line, @"^(\s*)([-*+]|\d+[.)])\s+(.*)$");
            if (heading.Success || bullet.Success || line.Trim().Length == 0 || line.StartsWith('>') || line.Trim() is "---" or "***")
            {
                if (paragraph.Count > 0) { yield return new Block(Inline(string.Join(" ", paragraph)), size, false, false, 0, size * 0.6f, null); paragraph.Clear(); }
            }
            if (heading.Success)
            {
                var level = heading.Groups[1].Length;
                yield return new Block(Inline(heading.Groups[2].Value), size * (level switch { 1 => 2f, 2 => 1.6f, 3 => 1.3f, _ => 1.1f }), true, false, 0, size * 1.2f, null);
            }
            else if (bullet.Success)
            {
                var marker = char.IsDigit(bullet.Groups[2].Value[0]) ? bullet.Groups[2].Value : "•";
                yield return new Block(Inline(bullet.Groups[3].Value), size, false, false, 14 + bullet.Groups[1].Value.Length * 6, size * 0.2f, marker);
            }
            else if (line.StartsWith('>')) yield return new Block(Inline(line.TrimStart('>', ' ')), size, false, false, 16, size * 0.4f, "│");
            else if (line.Trim() is "---" or "***") yield return new Block("", size, false, false, 0, size, "rule");
            else if (line.Trim().Length > 0) paragraph.Add(line.Trim());
        }
    }

    /// <summary>Markdown emphasis and links shown as plain words.</summary>
    private static string Inline(string s)
    {
        s = System.Text.RegularExpressions.Regex.Replace(s, @"!\[([^\]]*)\]\([^)]*\)", "$1");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\[([^\]]*)\]\(([^)\s]*)[^)]*\)", "$1 ($2)");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(\*\*|__)(.+?)\1", "$2");
        s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<![\w*])[*_](.+?)[*_](?![\w*])", "$1");
        return s.Replace("`", "");
    }

    private static void Layout(string text, string path, float pw, float ph, float size, bool markdown, CancellationToken ct)
    {
        const float margin = 56;
        var maxWidth = pw - margin * 2;
        using var stream = File.Create(path);
        using var doc = SKDocument.CreatePdf(stream);
        var regular = SKTypeface.Default;
        var bold = SKTypeface.FromFamilyName(null, SKFontStyle.Bold) ?? regular;
        var mono = SKTypeface.FromFamilyName("Consolas") ?? SKTypeface.FromFamilyName("Courier New") ?? SKTypeface.FromFamilyName("monospace") ?? regular;
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        SKCanvas? canvas = null;
        var y = 0f;
        void NewPage()
        {
            if (canvas != null) doc.EndPage();
            canvas = doc.BeginPage(pw, ph);
            y = margin;
        }
        NewPage();
        foreach (var block in Blocks(text, size, markdown))
        {
            ct.ThrowIfCancellationRequested();
            using var font = new SKFont(block.Mono ? mono : block.Bold ? bold : regular, block.Size);
            var lineHeight = font.Spacing * 1.15f;
            y += block.SpaceBefore;
            if (block.Bullet == "rule")
            {
                if (y + lineHeight > ph - margin) NewPage();
                using var line = new SKPaint { Color = SKColors.Gray, StrokeWidth = 0.7f };
                canvas!.DrawLine(margin, y + lineHeight / 2, pw - margin, y + lineHeight / 2, line);
                y += lineHeight;
                continue;
            }
            var lines = WrapLine(block.Text.Replace("\t", "    "), font, maxWidth - block.Indent);
            for (var i = 0; i < lines.Count; i++)
            {
                if (y + lineHeight > ph - margin) NewPage();
                if (i == 0 && block.Bullet != null) canvas!.DrawText(block.Bullet, margin + block.Indent - 12, y - font.Metrics.Ascent, font, paint);
                canvas!.DrawText(lines[i], margin + block.Indent, y - font.Metrics.Ascent, font, paint);
                y += lineHeight;
            }
        }
        doc.EndPage();
        doc.Close();
    }

    private static List<string> WrapLine(string text, SKFont font, float maxWidth)
    {
        if (text.Length == 0) return [""];
        var lines = new List<string>();
        var current = "";
        foreach (var word in text.Split(' '))
        {
            var candidate = current.Length == 0 ? word : current + " " + word;
            if (font.MeasureText(candidate) <= maxWidth) { current = candidate; continue; }
            if (current.Length > 0) lines.Add(current);
            current = word;
            while (current.Length > 1 && font.MeasureText(current) > maxWidth)
            {
                var n = current.Length - 1;
                while (n > 1 && font.MeasureText(current[..n]) > maxWidth) n--;
                lines.Add(current[..n]);
                current = current[n..];
            }
        }
        lines.Add(current);
        return lines;
    }
}
