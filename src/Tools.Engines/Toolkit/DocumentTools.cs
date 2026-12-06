using System.Globalization;
using SkiaSharp;
using Tools.Core.Toolkit;

namespace Tools.Engines.Toolkit;

/// <summary>Invoices, receipts, quotes and other business papers, written as A4 PDFs from a list of lines.</summary>
public static class DocumentTools
{
    public const string Category = "Business documents";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>What a kind of document shows. Columns: "item" (description, qty, price), "hours" (date, task, hours) or "expense" (date, description, category, amount), or "ship" (description, qty).</summary>
    public sealed record Kind(string Id, string Name, string Title, string Columns, string ToLabel, bool Due, bool Paid);

    public static readonly Kind[] Kinds =
    [
        new("invoice-generator", "Invoice", "INVOICE", "item", "Bill to", Due: true, Paid: false),
        new("proforma-invoice", "Proforma invoice", "PROFORMA INVOICE", "item", "Bill to", Due: true, Paid: false),
        new("bill-generator", "Bill", "BILL", "item", "Bill to", Due: true, Paid: false),
        new("receipt-generator", "Receipt", "RECEIPT", "item", "Received from", Due: false, Paid: true),
        new("quote-generator", "Quote", "QUOTE", "item", "Prepared for", Due: false, Paid: false),
        new("purchase-order", "Purchase order", "PURCHASE ORDER", "item", "Vendor", Due: false, Paid: false),
        new("credit-note", "Credit note", "CREDIT NOTE", "item", "Credit to", Due: false, Paid: false),
        new("packing-slip", "Packing slip", "PACKING SLIP", "ship", "Ship to", Due: false, Paid: false),
        new("invoice-hours", "Invoice for hours", "INVOICE", "hours", "Bill to", Due: true, Paid: false),
        new("expense-report", "Expense report", "EXPENSE REPORT", "expense", "Submitted to", Due: false, Paid: false),
    ];

    public sealed record Line(string[] Cells, double Qty, double Price)
    {
        public double Amount => Qty * Price;
    }

    private static double Num(string s, string what)
    {
        var t = s.Trim().TrimStart('$', '€', '£', '₹', '¥').Replace(",", "", StringComparison.Ordinal);
        if (t.Length == 0) return 0;
        return double.TryParse(t, NumberStyles.Float, Inv, out var v) ? v : throw new ToolException($"\"{s.Trim()}\" in the {what} column is not a number.");
    }

    /// <summary>Reads the lines: one per row, cells split by |, tab, ; or comma.</summary>
    public static List<Line> Lines(string text, string columns)
    {
        if (text.Trim().Length == 0) throw new ToolException(columns switch
        {
            "hours" => "Add one line per entry: date | task | hours.",
            "expense" => "Add one line per expense: date | description | category | amount.",
            "ship" => "Add one line per item: description | quantity.",
            _ => "Add one line per item: description | quantity | price.",
        });
        var lines = new List<Line>();
        foreach (var row in TextTools.SplitLines(text).Where(l => l.Trim().Length > 0))
        {
            var r = WebTools.ReadDelimited(row)[0];
            string C(int i) => i < r.Count ? r[i] : "";
            lines.Add(columns switch
            {
                "hours" => new Line([C(0), C(1)], Num(C(2), "hours"), 0),
                "expense" => new Line([C(0), C(1), C(2)], 1, Num(C(3), "amount")),
                "ship" => new Line([C(0)], r.Count > 1 ? Num(C(1), "quantity") : 1, 0),
                _ => r.Count == 2 ? new Line([C(0)], 1, Num(C(1), "price")) : new Line([C(0)], r.Count > 1 ? Num(C(1), "quantity") : 1, Num(C(2), "price")),
            });
        }
        return lines;
    }

    public sealed record Totals(double Subtotal, double Discount, double Tax, double Shipping, double Total, double Paid, double Due);

    public static Totals Sum(IReadOnlyList<Line> lines, double discountPct, double taxPct, double shipping, double paid)
    {
        var sub = Math.Round(lines.Sum(l => l.Amount), 2);
        var discount = Math.Round(sub * discountPct / 100, 2);
        var tax = Math.Round((sub - discount) * taxPct / 100, 2);
        var total = Math.Round(sub - discount + tax + shipping, 2);
        return new Totals(sub, discount, tax, shipping, total, paid, Math.Round(total - paid, 2));
    }

    private static string Money(double v, string currency) =>
        (v < 0 ? "-" : "") + currency + Math.Abs(v).ToString("#,0.00", Inv);

    private static string Qty(double v) => v.ToString("#,0.##", Inv);

    // ---------- drawing ----------

    private const float PageW = 595.28f, PageH = 841.89f, Margin = 48;

    private sealed class Writer : IDisposable
    {
        public readonly SKDocument Doc;
        public SKCanvas Canvas = null!;
        public float Y;
        public readonly SKTypeface Regular = SKTypeface.FromFamilyName(null, SKFontStyle.Normal) ?? SKTypeface.Default;
        public readonly SKTypeface Bold = SKTypeface.FromFamilyName(null, SKFontStyle.Bold) ?? SKTypeface.Default;
        public readonly SKColor Accent;
        public int Pages;

        public Writer(Stream s, SKColor accent, string title)
        {
            Doc = SKDocument.CreatePdf(s, new SKDocumentPdfMetadata { Title = title, Creator = "Tools", Producer = "Tools" });
            Accent = accent;
            NewPage();
        }

        public void NewPage()
        {
            if (Pages > 0) Doc.EndPage();
            Canvas = Doc.BeginPage(PageW, PageH);
            Pages++;
            Y = Margin;
        }

        public float Text(string s, float x, float y, float size, bool bold = false, SKColor? color = null, SKTextAlign align = SKTextAlign.Left)
        {
            using var font = new SKFont(bold ? Bold : Regular, size);
            using var paint = new SKPaint { Color = color ?? new SKColor(0x22, 0x22, 0x22), IsAntialias = true };
            Canvas.DrawText(s, x, y, align, font, paint);
            return font.MeasureText(s);
        }

        public static List<string> Wrap(string s, float width, float size, SKTypeface face)
        {
            using var font = new SKFont(face, size);
            var lines = new List<string>();
            foreach (var para in s.Replace("\r", "").Split('\n'))
            {
                var line = "";
                foreach (var word in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var next = line.Length == 0 ? word : line + " " + word;
                    if (font.MeasureText(next) <= width || line.Length == 0) line = next;
                    else { lines.Add(line); line = word; }
                }
                lines.Add(line);
            }
            return lines;
        }

        public void Rule(float y, SKColor color, float thickness = 0.75f)
        {
            using var paint = new SKPaint { Color = color, StrokeWidth = thickness };
            Canvas.DrawLine(Margin, y, PageW - Margin, y, paint);
        }

        public void Fill(SKRect r, SKColor color)
        {
            using var paint = new SKPaint { Color = color };
            Canvas.DrawRect(r, paint);
        }

        public void Dispose()
        {
            Doc.EndPage();
            Doc.Close();
            Doc.Dispose();
        }
    }

    public static string Render(Kind kind, IReadOnlyList<Line> lines, ToolArgs a, string output)
    {
        var currency = a.Text("currency");
        var rate = a.Number("rate");
        var priced = kind.Columns == "hours" ? lines.Select(l => l with { Price = rate }).ToList() : lines.ToList();
        var totals = Sum(priced, a.Number("discount"), a.Number("tax"), a.Number("shipping"), kind.Paid ? 0 : a.Number("paid"));
        if (kind.Paid) totals = totals with { Paid = totals.Total, Due = 0 };
        var accent = Img.ParseColor(a.Text("color"));
        var grey = new SKColor(0x6B, 0x72, 0x80);
        var light = new SKColor(0xE5, 0xE7, 0xEB);

        using (var stream = File.Create(output))
        using (var w = new Writer(stream, accent, $"{kind.Name} {a.Text("number")}".Trim()))
        {
            // Header: title left, number and dates right.
            w.Text(a.Text("title").Trim().Length > 0 ? a.Text("title").Trim().ToUpperInvariant() : kind.Title, Margin, Margin + 22, 24, bold: true, color: accent);
            var right = PageW - Margin;
            var hy = Margin + 8;
            void Meta(string label, string value)
            {
                if (value.Trim().Length == 0) return;
                w.Text(label, right - 110, hy, 9, color: grey, align: SKTextAlign.Right);
                w.Text(value.Trim(), right, hy, 9, bold: true, align: SKTextAlign.Right);
                hy += 14;
            }
            var date = a.Text("date").Trim().Length > 0 ? DateTools.Date(a.Text("date")) : DateTools.Now().UtcDateTime.Date;
            Meta(kind.Title.Contains("ORDER") ? "PO number" : "Number", a.Text("number"));
            Meta("Date", date.ToString("d MMM yyyy", Inv));
            if (kind.Due && a.Int("dueDays") > 0) Meta("Due", date.AddDays(a.Int("dueDays")).ToString("d MMM yyyy", Inv));
            if (kind.Id == "quote-generator" && a.Int("dueDays") > 0) Meta("Valid until", date.AddDays(a.Int("dueDays")).ToString("d MMM yyyy", Inv));
            w.Y = Math.Max(Margin + 40, hy) + 18;

            // From and to.
            var colW = (PageW - 2 * Margin - 24) / 2;
            float Block(string label, string body, float x)
            {
                var y = w.Y;
                w.Text(label.ToUpperInvariant(), x, y, 8, bold: true, color: grey);
                y += 14;
                foreach (var (l, i) in Writer.Wrap(body.Replace("\\n", "\n"), colW, 10, w.Regular).Select((l, i) => (l, i)))
                {
                    w.Text(l, x, y, 10, bold: i == 0);
                    y += 13;
                }
                return y;
            }
            var end = Math.Max(Block("From", a.Text("from"), Margin), Block(kind.ToLabel, a.Text("to"), Margin + colW + 24));
            w.Y = end + 20;

            // Table.
            var cols = kind.Columns switch
            {
                "hours" => new[] { ("Date", 0.16f, SKTextAlign.Left), ("Task", 0.44f, SKTextAlign.Left), ("Hours", 0.12f, SKTextAlign.Right), ("Rate", 0.13f, SKTextAlign.Right), ("Amount", 0.15f, SKTextAlign.Right) },
                "expense" => [("Date", 0.15f, SKTextAlign.Left), ("Description", 0.45f, SKTextAlign.Left), ("Category", 0.22f, SKTextAlign.Left), ("Amount", 0.18f, SKTextAlign.Right)],
                "ship" => [("Item", 0.8f, SKTextAlign.Left), ("Quantity", 0.2f, SKTextAlign.Right)],
                _ => [("Description", 0.52f, SKTextAlign.Left), ("Qty", 0.12f, SKTextAlign.Right), ("Price", 0.18f, SKTextAlign.Right), ("Amount", 0.18f, SKTextAlign.Right)],
            };
            var tableW = PageW - 2 * Margin;
            var xs = new float[cols.Length + 1];
            xs[0] = Margin;
            for (var i = 0; i < cols.Length; i++) xs[i + 1] = xs[i] + cols[i].Item2 * tableW;
            float X(int i) => cols[i].Item3 == SKTextAlign.Right ? xs[i + 1] - 6 : xs[i] + 6;

            void HeaderRow()
            {
                w.Fill(SKRect.Create(Margin, w.Y, tableW, 22), accent);
                for (var i = 0; i < cols.Length; i++) w.Text(cols[i].Item1, X(i), w.Y + 15, 9, bold: true, color: SKColors.White, align: cols[i].Item3);
                w.Y += 22;
            }
            HeaderRow();

            var wrapCol = kind.Columns switch { "hours" or "expense" => 1, _ => 0 };
            foreach (var line in priced)
            {
                var cells = kind.Columns switch
                {
                    "hours" => new[] { line.Cells[0], line.Cells[1], Qty(line.Qty), Money(line.Price, currency), Money(line.Amount, currency) },
                    "expense" => [line.Cells[0], line.Cells[1], line.Cells[2], Money(line.Price, currency)],
                    "ship" => [line.Cells[0], Qty(line.Qty)],
                    _ => [line.Cells[0], Qty(line.Qty), Money(line.Price, currency), Money(line.Amount, currency)],
                };
                var wrapped = Writer.Wrap(cells[wrapCol], xs[wrapCol + 1] - xs[wrapCol] - 12, 10, w.Regular);
                var rowH = 10 + wrapped.Count * 13;
                if (w.Y + rowH > PageH - Margin - 30) { w.NewPage(); HeaderRow(); }
                for (var i = 0; i < cols.Length; i++)
                {
                    if (i == wrapCol)
                        for (var k = 0; k < wrapped.Count; k++) w.Text(wrapped[k], X(i), w.Y + 16 + k * 13, 10);
                    else w.Text(cells[i], X(i), w.Y + 16, 10, align: cols[i].Item3);
                }
                w.Y += rowH;
                w.Rule(w.Y, light);
            }

            // Totals.
            if (kind.Columns != "ship")
            {
                var rows = new List<(string, string, bool)> { ("Subtotal", Money(totals.Subtotal, currency), false) };
                if (totals.Discount != 0) rows.Add(($"Discount ({Qty(a.Number("discount"))}%)", Money(-totals.Discount, currency), false));
                if (totals.Tax != 0) rows.Add(($"{a.Text("taxName").Trim() switch { "" => "Tax", var n => n }} ({Qty(a.Number("tax"))}%)", Money(totals.Tax, currency), false));
                if (totals.Shipping != 0) rows.Add(("Shipping", Money(totals.Shipping, currency), false));
                rows.Add((kind.Id == "credit-note" ? "Total credit" : "Total", Money(totals.Total, currency), true));
                if (kind.Paid) rows.Add(("Paid", Money(totals.Paid, currency), false));
                else if (totals.Paid > 0) { rows.Add(("Paid", Money(-totals.Paid, currency), false)); rows.Add(("Balance due", Money(totals.Due, currency), true)); }
                if (w.Y + rows.Count * 18 + 20 > PageH - Margin) w.NewPage();
                w.Y += 12;
                foreach (var (label, value, strong) in rows)
                {
                    if (strong) { w.Fill(SKRect.Create(right - 220, w.Y - 2, 220, 20), new SKColor(accent.Red, accent.Green, accent.Blue, 28)); }
                    w.Text(label, right - 110, w.Y + 12, strong ? 11 : 10, bold: strong, color: strong ? null : grey, align: SKTextAlign.Right);
                    w.Text(value, right - 6, w.Y + 12, strong ? 11 : 10, bold: strong, align: SKTextAlign.Right);
                    w.Y += 20;
                }
            }
            else
            {
                w.Y += 16;
                w.Text($"Total items: {Qty(priced.Sum(l => l.Qty))}", Margin, w.Y, 10, bold: true);
                w.Y += 10;
            }

            // Notes.
            var notes = a.Text("notes").Replace("\\n", "\n").Trim();
            if (notes.Length > 0)
            {
                var wrappedNotes = Writer.Wrap(notes, tableW, 9, w.Regular);
                if (w.Y + 40 + wrappedNotes.Count * 12 > PageH - Margin) w.NewPage();
                w.Y += 28;
                w.Text("NOTES", Margin, w.Y, 8, bold: true, color: grey);
                w.Y += 14;
                foreach (var l in wrappedNotes) { w.Text(l, Margin, w.Y, 9, color: grey); w.Y += 12; }
            }
        }
        return output;
    }

    public static IEnumerable<ITool> All()
    {
        foreach (var kind in Kinds)
        {
            var parameters = new List<ToolParam>
            {
                new("number", kind.Id == "purchase-order" ? "PO number" : "Number", ParamType.Text, kind.Id switch { "purchase-order" => "PO-0001", "quote-generator" => "Q-0001", "credit-note" => "CN-0001", "receipt-generator" => "R-0001", _ => "0001" }),
                new("date", "Date (blank = today)", ParamType.Text, ""),
                new("from", "From (name, address; new lines as \\n)", ParamType.Text, "Your Company\\nyou@example.com"),
                new("to", kind.ToLabel, ParamType.Text, "Client Name\\nclient@example.com"),
                new("currency", "Currency sign", ParamType.Text, "$"),
            };
            if (kind.Columns == "hours") parameters.Add(new("rate", "Hourly rate", ParamType.Number, "50", Min: 0));
            if (kind.Columns != "ship")
            {
                parameters.Add(new("tax", "Tax (%)", ParamType.Number, "0", Min: 0, Max: 100));
                parameters.Add(new("taxName", "Tax name (VAT, GST, Sales tax)", ParamType.Text, "Tax"));
                parameters.Add(new("discount", "Discount (%)", ParamType.Number, "0", Min: 0, Max: 100));
                parameters.Add(new("shipping", "Shipping", ParamType.Number, "0", Min: 0));
                if (!kind.Paid && kind.Due) parameters.Add(new("paid", "Already paid", ParamType.Number, "0", Min: 0));
            }
            if (kind.Due || kind.Id == "quote-generator") parameters.Add(new("dueDays", kind.Due ? "Due in (days)" : "Valid for (days)", ParamType.Number, kind.Due ? "14" : "30", Min: 0, Max: 365));
            parameters.Add(new("notes", "Notes (payment details, terms)", ParamType.Text, ""));
            parameters.Add(new("title", "Title (blank = " + kind.Title.ToLowerInvariant() + ")", ParamType.Text, ""));
            parameters.Add(new("color", "Accent colour", ParamType.Text, "#2563EB"));
            yield return new DocumentTool(kind, [.. parameters]);
        }
    }

    private sealed class DocumentTool(Kind kind, ToolParam[] parameters) : ITool
    {
        public string Id => kind.Id;
        public string Name => kind.Name;
        public string Category => DocumentTools.Category;
        public ToolInput Input => ToolInput.Text;
        public IReadOnlyList<ToolParam> Params => parameters;

        public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default) => Task.Run(() =>
        {
            if (string.IsNullOrEmpty(request.OutputFolder)) throw new ToolException("Choose a folder to save the PDF in.");
            var a = new ToolArgs(parameters, request.Values);
            var lines = Lines(request.Text ?? "", kind.Columns);
            Directory.CreateDirectory(request.OutputFolder);
            var stem = TextTools.Slug($"{kind.Name} {a.Text("number")}");
            var output = Tools.Core.Conversion.OutputPathResolver.Named(stem, stem, "pdf", request.OutputFolder, File.Exists);
            Render(kind, lines, a, output);
            var total = kind.Columns is "ship" ? "" : $" Total {Money(Sum(kind.Columns == "hours" ? lines.Select(l => l with { Price = a.Number("rate") }).ToList() : lines, a.Number("discount"), a.Number("tax"), a.Number("shipping"), 0).Total, a.Text("currency"))}.";
            return new ToolResult($"{kind.Name} saved with {lines.Count} line{(lines.Count == 1 ? "" : "s")}.{total}", [output]);
        }, cancellationToken);
    }
}
