using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using ExcelDataReader;
using Tools.Core.Conversion;

namespace Tools.Engines;

/// <summary>
/// Spreadsheets without Office or LibreOffice: XLSX and XLS read with ExcelDataReader (one CSV per sheet), and CSV
/// written as a simple XLSX (one sheet, numbers as numbers, everything else as text).
/// </summary>
public sealed class SpreadsheetConverter : IConverter
{
    static SpreadsheetConverter() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // old XLS code pages

    public string Id => "spreadsheets";
    public string DisplayName => "Spreadsheets";
    public IReadOnlyList<ConversionEdge> Edges { get; } = [new("xlsx", "csv"), new("xls", "csv"), new("csv", "xlsx", 15)];
    public EngineStatus GetStatus() => EngineStatus.Ready;

    public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<string>>(() =>
        step.To == "xlsx"
            ? WriteXlsx(DataConverter.ParseCsv(File.ReadAllText(step.InputPath)), step.OutputPath)
            : ReadSheets(step, cancellationToken), cancellationToken);

    private static IReadOnlyList<string> ReadSheets(ConversionStep step, CancellationToken ct)
    {
        var sheets = new List<List<List<string>>>();
        using (var stream = File.OpenRead(step.InputPath))
        using (var reader = ExcelReaderFactory.CreateReader(stream))
        {
            do
            {
                var rows = new List<List<string>>();
                while (reader.Read())
                {
                    ct.ThrowIfCancellationRequested();
                    var row = new List<string>();
                    for (var i = 0; i < reader.FieldCount; i++)
                        row.Add(Text(reader.GetValue(i)));
                    rows.Add(row);
                }
                // Trailing empty rows and columns are what Excel shows as nothing.
                while (rows.Count > 0 && rows[^1].All(c => c.Length == 0)) rows.RemoveAt(rows.Count - 1);
                var width = rows.Count == 0 ? 0 : rows.Max(r => r.FindLastIndex(c => c.Length > 0) + 1);
                sheets.Add(rows.Select(r => r.Take(width).ToList()).ToList());
            } while (reader.NextResult());
        }

        if (sheets.Count <= 1)
        {
            File.WriteAllText(step.OutputPath, DataConverter.WriteDelimited(sheets.FirstOrDefault() ?? [], ','), new UTF8Encoding(true));
            return [step.OutputPath];
        }
        var outputs = new List<string>();
        for (var n = 0; n < sheets.Count; n++)
        {
            var path = Path.Combine(Path.GetDirectoryName(step.OutputPath)!,
                $"{Path.GetFileNameWithoutExtension(step.OutputPath)}-{n + 1}.csv");
            File.WriteAllText(path, DataConverter.WriteDelimited(sheets[n], ','), new UTF8Encoding(true));
            outputs.Add(path);
        }
        return outputs;
    }

    private static string Text(object? value) => value switch
    {
        null => "",
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        double n => n.ToString("R", CultureInfo.InvariantCulture),
        bool b => b ? "TRUE" : "FALSE",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    /// <summary>The smallest valid XLSX: one sheet, inline strings, so it needs no shared-strings table.</summary>
    private static IReadOnlyList<string> WriteXlsx(List<List<string>> rows, string output)
    {
        using (var zip = ZipFile.Open(output, ZipArchiveMode.Create))
        {
            void Add(string name, string xml)
            {
                using var w = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
                w.Write(xml);
            }

            Add("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""");
            Add("_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Add("xl/workbook.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>""");
            Add("xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>""");

            var sheet = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>""");
            for (var r = 0; r < rows.Count; r++)
            {
                sheet.Append($"<row r=\"{r + 1}\">");
                for (var c = 0; c < rows[r].Count; c++)
                {
                    var value = rows[r][c];
                    if (value.Length == 0) continue;
                    var cell = Column(c) + (r + 1);
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _) && value.Trim() == value && !value.StartsWith('0') || value == "0")
                        sheet.Append($"<c r=\"{cell}\"><v>{value}</v></c>");
                    else
                        sheet.Append($"<c r=\"{cell}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(value)}</t></is></c>");
                }
                sheet.Append("</row>");
            }
            sheet.Append("</sheetData></worksheet>");
            Add("xl/worksheets/sheet1.xml", sheet.ToString());
        }
        return [output];
    }

    /// <summary>0 gives A, 25 gives Z, 26 gives AA.</summary>
    internal static string Column(int index)
    {
        var name = "";
        for (index++; index > 0; index = (index - 1) / 26)
            name = (char)('A' + (index - 1) % 26) + name;
        return name;
    }
}
