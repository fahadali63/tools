using System.Globalization;
using System.Text;
using System.Text.Json;
using Tools.Core.Conversion;
using YamlDotNet.Serialization;

namespace Tools.Engines;

/// <summary>JSON, YAML and CSV into each other. Other pairs chain through JSON (YAML to CSV is YAML to JSON to CSV).</summary>
public sealed class DataConverter : IConverter
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    public string Id => "data";
    public string DisplayName => "Data files";

    public IReadOnlyList<ConversionEdge> Edges { get; } =
    [
        new("json", "yaml"), new("yaml", "json"), new("json", "csv"), new("csv", "json"),
        new("csv", "tsv"), new("tsv", "csv"),
    ];

    public EngineStatus GetStatus() => EngineStatus.Ready;

    public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<string>>(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var input = File.ReadAllText(step.InputPath);
        var output = (step.From, step.To) switch
        {
            ("json", "yaml") => JsonToYaml(input),
            ("yaml", "json") => YamlToJson(input),
            ("json", "csv") => JsonToCsv(input),
            ("csv", "json") => CsvToJson(input),
            ("csv", "tsv") => WriteDelimited(ParseCsv(input), '\t'),
            ("tsv", "csv") => WriteDelimited(ParseTsv(input), ','),
            _ => throw new NotSupportedException($"{step.From} to {step.To}"),
        };
        File.WriteAllText(step.OutputPath, output, new UTF8Encoding(false));
        return [step.OutputPath];
    }, cancellationToken);

    // ---- JSON <-> YAML ----

    public static string JsonToYaml(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return new SerializerBuilder().Build().Serialize(ToPlain(doc.RootElement));
    }

    public static string YamlToJson(string yaml)
    {
        var root = new DeserializerBuilder().Build().Deserialize<object?>(yaml);
        return JsonSerializer.Serialize(Normalize(root), Pretty);
    }

    private static object? ToPlain(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().ToDictionary(p => p.Name, p => ToPlain(p.Value)),
        JsonValueKind.Array => e.EnumerateArray().Select(ToPlain).ToList(),
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.TryGetInt64(out var l) ? l : e.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    /// <summary>YamlDotNet gives dictionaries with object keys and every scalar as text; make them JSON-friendly.</summary>
    private static object? Normalize(object? value) => value switch
    {
        IDictionary<object, object> map => map.ToDictionary(p => Convert.ToString(p.Key, CultureInfo.InvariantCulture) ?? "", p => Normalize(p.Value)),
        IList<object> list => list.Select(Normalize).ToList(),
        string s => Scalar(s),
        _ => value,
    };

    private static object? Scalar(string s)
    {
        if (s is "null" or "~" or "") return null;
        if (s is "true" or "True") return true;
        if (s is "false" or "False") return false;
        if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)) return l;
        if (s.Contains('.') && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
        return s;
    }

    // ---- JSON <-> CSV ----

    /// <summary>An array of objects becomes rows; one object becomes one row. Nested values are written as JSON text.</summary>
    public static string JsonToCsv(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var rows = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
        if (rows.Any(r => r.ValueKind != JsonValueKind.Object))
            throw new InvalidDataException("CSV needs a JSON array of objects.");

        var columns = new List<string>();
        foreach (var row in rows)
            foreach (var p in row.EnumerateObject())
                if (!columns.Contains(p.Name)) columns.Add(p.Name);

        var sb = new StringBuilder();
        sb.Append(string.Join(",", columns.Select(Quote))).Append("\r\n");
        foreach (var row in rows)
        {
            var cells = columns.Select(c => row.TryGetProperty(c, out var v) ? Cell(v) : "");
            sb.Append(string.Join(",", cells.Select(Quote))).Append("\r\n");
        }
        return sb.ToString();
    }

    private static string Cell(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? "",
        JsonValueKind.Null => "",
        JsonValueKind.Object or JsonValueKind.Array => v.GetRawText(),
        _ => v.GetRawText(),
    };

    private static string Quote(string cell) =>
        cell.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + cell.Replace("\"", "\"\"") + "\"" : cell;

    /// <summary>First row is the header. Every value stays text, so nothing is guessed or lost.</summary>
    public static string CsvToJson(string csv)
    {
        var table = ParseCsv(csv);
        if (table.Count == 0) return "[]";
        var header = table[0];
        var rows = table.Skip(1).Select(r =>
        {
            var obj = new Dictionary<string, string>();
            for (var i = 0; i < header.Count; i++)
                obj[header[i]] = i < r.Count ? r[i] : "";
            return obj;
        });
        return JsonSerializer.Serialize(rows, Pretty);
    }

    /// <summary>TSV has no quoting: a tab or line break inside a value becomes a space.</summary>
    public static List<List<string>> ParseTsv(string text) =>
        text.TrimStart('\uFEFF').Replace("\r\n", "\n").Split('\n')
            .Select((line, i) => (line, i)).Where(x => x.line.Length > 0 || x.i == 0)
            .Select(x => x.line.Split('\t').ToList()).Where(r => !(r.Count == 1 && r[0].Length == 0)).ToList();

    public static string WriteDelimited(List<List<string>> rows, char separator)
    {
        var sb = new StringBuilder();
        foreach (var row in rows)
        {
            var cells = separator == ','
                ? row.Select(Quote)
                : row.Select(c => c.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
            sb.Append(string.Join(separator, cells)).Append("\r\n");
        }
        return sb.ToString();
    }

    public static List<List<string>> ParseCsv(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        if (text.Length > 0 && text[0] == '﻿') text = text[1..];

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else cell.Append(c);
            }
            else if (c == '"') inQuotes = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\r' || c == '\n')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                rows.Add(row); row = [];
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }
        return rows;
    }
}
