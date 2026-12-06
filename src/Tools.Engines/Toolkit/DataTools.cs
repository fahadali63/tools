using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Tools.Core.Toolkit;

namespace Tools.Engines.Toolkit;

/// <summary>JSON, CSV, YAML, XML and SQL helpers, plus diff. Text in, text out.</summary>
public static class DataTools
{
    public const string Json = "JSON";
    public const string Csv = "CSV";
    public const string Markup = "YAML, XML and SQL";

    internal static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonNodeOptions NodeOptions = new();
    private static readonly JsonDocumentOptions DocOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 256 };

    private static ToolParam Indent() => new("indent", "Indent", ParamType.Choice, "2", ["2", "4", "tab"]);
    private static ToolParam Column(string name = "column", string label = "Column") => new(name, label);

    public static IEnumerable<ITool> All()
    {
        // JSON
        yield return new TextTool("json-formatter", "JSON formatter", Json, (s, a) => FormatJson(Parse(s), a.Choice("indent")), Indent());
        yield return new TextTool("json-minifier", "JSON minifier", Json, (s, _) => Parse(s)?.ToJsonString(Relaxed) ?? "null");
        yield return new TextTool("json-validator", "JSON validator", Json, (s, _) => ValidateJson(s));
        yield return new TextTool("json-sort-keys", "Sort JSON keys", Json, (s, a) => FormatJson(SortKeys(Parse(s)), a.Choice("indent")), Indent());
        yield return new TextTool("json-flatten", "Flatten JSON", Json, (s, a) => FormatJson(Flatten(Parse(s), a.Text("separator", ".")), "2"),
            new ToolParam("separator", "Key separator", ParamType.Text, "."));
        yield return new TextTool("json-unflatten", "Unflatten JSON", Json, (s, a) => FormatJson(Unflatten(Parse(s), a.Text("separator", ".")), "2"),
            new ToolParam("separator", "Key separator", ParamType.Text, "."));
        yield return new TextTool("json-to-typescript", "JSON to TypeScript", Json, (s, a) => TypeScript.From(Parse(s), a.Text("name", "Root")),
            new ToolParam("name", "Root type name", ParamType.Text, "Root"));
        yield return new TextTool("json-path", "JSON path query", Json, (s, a) => JsonPath(Parse(s), a.Text("path", "$")),
            new ToolParam("path", "Path (e.g. $.items[*].name)", ParamType.Text, "$"));
        yield return new TextTool("json-diff", "JSON diff", Json, (s, a) => JsonDiff(Parse(s), Parse(a.Text("other"))),
            new ToolParam("other", "Second JSON"));
        yield return new TextTool("json-to-csv", "JSON to CSV", Json, (s, _) => Wrap(() => DataConverter.JsonToCsv(s)));
        yield return new TextTool("json-to-sql", "JSON to SQL inserts", Json,
            (s, a) => Sql.Inserts(Table.FromCsv(Wrap(() => DataConverter.JsonToCsv(s)), ','), a.Text("table", "items"), a.Bool("create")),
            new ToolParam("table", "Table name", ParamType.Text, "items"), new ToolParam("create", "Add CREATE TABLE", ParamType.Bool, "true"));

        // CSV
        yield return new TextTool("csv-to-json", "CSV to JSON", Csv, (s, a) => CsvToJson(Table.FromCsv(s, a.Text("delimiter")), a.Bool("types")),
            Delimiter(), new ToolParam("types", "Turn numbers and true/false into JSON values", ParamType.Bool, "false"));
        yield return new TextTool("csv-to-tsv", "CSV to TSV", Csv, (s, a) => Table.FromCsv(s, a.Text("delimiter")).Write('\t'), Delimiter());
        yield return new TextTool("tsv-to-csv", "TSV to CSV", Csv, (s, _) => Table.FromCsv(s, "\t").Write(','));
        yield return new TextTool("csv-delimiter-converter", "Change CSV delimiter", Csv,
            (s, a) => Table.FromCsv(s, a.Text("delimiter")).Write(DelimiterChar(a.Choice("to"))),
            Delimiter(), new ToolParam("to", "New delimiter", ParamType.Choice, "comma", ["comma", "semicolon", "tab", "pipe"]));
        yield return new TextTool("csv-formatter", "CSV to table", Csv, (s, a) => Table.FromCsv(s, a.Text("delimiter")).Render(a.Choice("style")),
            Delimiter(), new ToolParam("style", "Style", ParamType.Choice, "markdown", ["markdown", "aligned", "html"]));
        yield return new TextTool("csv-analyzer", "CSV analyzer", Csv, (s, a) => Table.FromCsv(s, a.Text("delimiter")).Analyze(), Delimiter());
        yield return new TextTool("csv-studio", "CSV analyzer (full)", Csv, (s, a) => Table.FromCsv(s, a.Text("delimiter")).Analyze(), Delimiter());
        yield return new TextTool("csv-validator", "CSV validator", Csv, (s, a) => ValidateCsv(s, a.Text("delimiter")), Delimiter());
        yield return new TextTool("csv-cleaner", "CSV cleaner", Csv, (s, a) => Table.FromCsv(s, a.Text("delimiter")).Clean(a.Bool("trim"), a.Bool("emptyRows"), a.Bool("duplicates")).Write(','),
            Delimiter(), new ToolParam("trim", "Trim cells", ParamType.Bool, "true"),
            new ToolParam("emptyRows", "Drop empty rows", ParamType.Bool, "true"),
            new ToolParam("duplicates", "Drop duplicate rows", ParamType.Bool, "false"));
        yield return new TextTool("csv-duplicates", "CSV duplicate rows", Csv, (s, a) => Table.FromCsv(s, a.Text("delimiter")).Duplicates(a.Text("column"), a.Choice("action")),
            Delimiter(), Column("column", "Compare by column (blank = whole row)"),
            new ToolParam("action", "Action", ParamType.Choice, "remove", ["remove", "show"]));
        yield return new TextTool("csv-missing", "CSV missing values", Csv, (s, a) => Table.FromCsv(s, a.Text("delimiter")).Missing(), Delimiter());
        yield return new TextTool("csv-sort-filter", "Sort and filter CSV", Csv,
            (s, a) => Table.FromCsv(s, a.Text("delimiter")).SortFilter(a.Text("sortBy"), a.Bool("descending"), a.Text("filterColumn"), a.Text("contains")).Write(','),
            Delimiter(), Column("sortBy", "Sort by column"), new ToolParam("descending", "Descending", ParamType.Bool, "false"),
            Column("filterColumn", "Filter column"), new ToolParam("contains", "Keep rows containing"));
        yield return new TextTool("csv-merge-columns", "Merge CSV columns", Csv,
            (s, a) => Table.FromCsv(s, a.Text("delimiter")).MergeColumns(a.Text("columns"), a.Text("separator", " "), a.Text("name", "merged"), a.Bool("keep")).Write(','),
            Delimiter(), new ToolParam("columns", "Columns (comma separated)"), new ToolParam("separator", "Join with", ParamType.Text, " "),
            new ToolParam("name", "New column name", ParamType.Text, "merged"), new ToolParam("keep", "Keep the original columns", ParamType.Bool, "false"));
        yield return new TextTool("csv-split-column", "Split a CSV column", Csv,
            (s, a) => Table.FromCsv(s, a.Text("delimiter")).SplitColumn(a.Text("column"), a.Text("separator", " ")).Write(','),
            Delimiter(), Column(), new ToolParam("separator", "Split on", ParamType.Text, " "));
        yield return new TextTool("csv-to-sql", "CSV to SQL", Csv,
            (s, a) => Sql.Inserts(Table.FromCsv(s, a.Text("delimiter")), a.Text("table", "items"), a.Bool("create")),
            Delimiter(), new ToolParam("table", "Table name", ParamType.Text, "items"), new ToolParam("create", "Add CREATE TABLE", ParamType.Bool, "true"));
        yield return new TextTool("sql-insert-generator", "SQL insert generator", Csv,
            (s, a) => Sql.Inserts(Table.FromCsv(s, a.Text("delimiter")), a.Text("table", "items"), a.Bool("create")),
            Delimiter(), new ToolParam("table", "Table name", ParamType.Text, "items"), new ToolParam("create", "Add CREATE TABLE", ParamType.Bool, "false"));

        // YAML, XML, SQL
        yield return new TextTool("yaml-formatter", "YAML formatter", Markup, (s, _) => Wrap(() => DataConverter.JsonToYaml(DataConverter.YamlToJson(s))));
        yield return new TextTool("yaml-json", "YAML and JSON", Markup,
            (s, a) => Wrap(() => a.Choice("to") == "json" ? DataConverter.YamlToJson(s) : DataConverter.JsonToYaml(s)),
            new ToolParam("to", "Convert to", ParamType.Choice, "json", ["json", "yaml"]));
        yield return new TextTool("xml-formatter", "XML formatter", Markup, (s, a) => FormatXml(s, a.Choice("indent"), a.Bool("minify")),
            Indent(), new ToolParam("minify", "Minify instead", ParamType.Bool, "false"));
        yield return new TextTool("xml-validator", "XML validator", Markup, (s, _) => ValidateXml(s));
        yield return new TextTool("sql-formatter", "SQL formatter", Markup, (s, a) => Sql.Format(s, a.Bool("uppercase")),
            new ToolParam("uppercase", "Uppercase keywords", ParamType.Bool, "true"));
        yield return new TextTool("sql-minifier", "SQL minifier", Markup, (s, _) => Sql.Minify(s));
        yield return new TextTool("sql-in-clause", "SQL IN clause", Markup, (s, a) => Sql.InClause(s, a.Bool("quote")),
            new ToolParam("quote", "Quote values", ParamType.Bool, "true"));

        // Diff
        yield return new TextTool("text-diff", "Text diff", "Compare", (s, a) => Diff.Unified(s, a.Text("other"), a.Bool("ignoreWhitespace")),
            new ToolParam("other", "Changed text"), new ToolParam("ignoreWhitespace", "Ignore spaces", ParamType.Bool, "false"));
        yield return new TextTool("diff-checker", "Diff checker", "Compare", (s, a) => Diff.Unified(s, a.Text("other"), a.Bool("ignoreWhitespace")),
            new ToolParam("other", "Changed text"), new ToolParam("ignoreWhitespace", "Ignore spaces", ParamType.Bool, "false"));
        yield return new TextTool("markdown-diff", "Markdown diff", "Compare", (s, a) => Diff.Unified(s, a.Text("other"), false),
            new ToolParam("other", "Changed Markdown"));
        yield return new FileTool("file-compare", "Compare two files", "Compare", ToolInput.Files, (r, _, ct) => CompareFiles(r.InputFiles, ct));
    }

    private static ToolParam Delimiter() => new("delimiter", "Delimiter (blank = detect)");

    internal static string Wrap(Func<string> f)
    {
        try { return f(); }
        catch (JsonException e) { throw new ToolException("Invalid JSON: " + e.Message); }
        catch (YamlDotNet.Core.YamlException e) { throw new ToolException("Invalid YAML: " + e.Message); }
        catch (InvalidDataException e) { throw new ToolException(e.Message); }
    }

    // ---------- JSON ----------

    public static JsonNode? Parse(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) throw new ToolException("Paste some JSON first.");
        try { return JsonNode.Parse(s, NodeOptions, DocOptions); }
        catch (JsonException e) { throw new ToolException("Invalid JSON: " + e.Message); }
    }

    public static string FormatJson(JsonNode? node, string indent)
    {
        if (node == null) return "null";
        var opts = new JsonSerializerOptions(Relaxed)
        {
            WriteIndented = true,
            NewLine = "\n",
            IndentCharacter = indent == "tab" ? '\t' : ' ',
            IndentSize = indent switch { "tab" => 1, "4" => 4, _ => 2 },
        };
        return node.ToJsonString(opts);
    }

    private static string ValidateJson(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "Empty input.";
        try
        {
            using var doc = JsonDocument.Parse(s, new JsonDocumentOptions { MaxDepth = 256 });
            var kind = doc.RootElement.ValueKind;
            return $"Valid JSON ({kind.ToString().ToLowerInvariant()}" + (kind == JsonValueKind.Array ? $", {doc.RootElement.GetArrayLength()} items)" : kind == JsonValueKind.Object ? $", {doc.RootElement.EnumerateObject().Count()} keys)" : ")");
        }
        catch (JsonException e)
        {
            return $"Invalid JSON at line {(e.LineNumber ?? 0) + 1}, position {(e.BytePositionInLine ?? 0) + 1}: {e.Message.Split(" LineNumber")[0]}";
        }
    }

    public static JsonNode? SortKeys(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, SortKeys(p.Value?.DeepClone())))),
        JsonArray a => new JsonArray(a.Select(x => SortKeys(x?.DeepClone())).ToArray()),
        _ => node?.DeepClone(),
    };

    public static JsonObject Flatten(JsonNode? node, string sep)
    {
        var result = new JsonObject();
        void Walk(JsonNode? n, string prefix)
        {
            switch (n)
            {
                case JsonObject o when o.Count > 0:
                    foreach (var p in o) Walk(p.Value, prefix.Length == 0 ? p.Key : prefix + sep + p.Key);
                    break;
                case JsonArray a when a.Count > 0:
                    for (var i = 0; i < a.Count; i++) Walk(a[i], prefix.Length == 0 ? i.ToString(CultureInfo.InvariantCulture) : prefix + sep + i.ToString(CultureInfo.InvariantCulture));
                    break;
                default:
                    result[prefix] = n?.DeepClone();
                    break;
            }
        }
        Walk(node, "");
        return result;
    }

    public static JsonNode? Unflatten(JsonNode? node, string sep)
    {
        if (node is not JsonObject flat) throw new ToolException("Unflatten needs a JSON object of keys like \"a.b.0\".");
        if (sep.Length == 0) throw new ToolException("The separator cannot be empty.");
        JsonNode root = new JsonObject();
        foreach (var (key, value) in flat)
        {
            var parts = key.Split(sep);
            JsonNode current = root;
            for (var i = 0; i < parts.Length; i++)
            {
                var last = i == parts.Length - 1;
                var nextIsIndex = !last && int.TryParse(parts[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out _);
                JsonNode? Make() => last ? value?.DeepClone() : nextIsIndex ? new JsonArray() : new JsonObject();
                if (current is JsonArray arr && int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var idx))
                {
                    while (arr.Count <= idx) arr.Add(null);
                    if (last) arr[idx] = Make();
                    else arr[idx] ??= Make();
                    if (!last) current = arr[idx]!;
                }
                else if (current is JsonObject obj)
                {
                    if (last) obj[parts[i]] = Make();
                    else
                    {
                        if (obj[parts[i]] is not (JsonObject or JsonArray)) obj[parts[i]] = Make();
                        current = obj[parts[i]]!;
                    }
                }
                else throw new ToolException($"Key \"{key}\" clashes with another key.");
            }
        }
        return root;
    }

    /// <summary>A small JSONPath: $, .name, ['name'], [n], [-n], [*], .*, and ..name (search all levels).</summary>
    public static string JsonPath(JsonNode? root, string path)
    {
        var tokens = Regex.Matches(path.Trim(), @"\.\.([\w$-]+)|\.([\w$-]+|\*)|\[\s*'([^']*)'\s*\]|\[\s*""([^""]*)""\s*\]|\[\s*(-?\d+|\*)\s*\]|^\$");
        var consumed = string.Concat(tokens.Select(t => t.Value));
        if (consumed.Replace(" ", "") != path.Trim().Replace(" ", "") || !path.TrimStart().StartsWith('$'))
            throw new ToolException("Paths look like $.items[0].name, $..id or $.list[*].title.");
        IEnumerable<JsonNode?> current = [root];
        foreach (Match t in tokens)
        {
            if (t.Value == "$") continue;
            if (t.Groups[1].Success) { var name = t.Groups[1].Value; current = current.SelectMany(n => Descend(n)).OfType<JsonObject>().Where(o => o.ContainsKey(name)).Select(o => o[name]).ToList(); continue; }
            var key = t.Groups[2].Success ? t.Groups[2].Value : t.Groups[3].Success ? t.Groups[3].Value : t.Groups[4].Success ? t.Groups[4].Value : null;
            var index = t.Groups[5].Success ? t.Groups[5].Value : null;
            current = current.SelectMany<JsonNode?, JsonNode?>(n =>
            {
                if (key == "*" || index == "*")
                    return n switch { JsonObject o => o.Select(p => p.Value), JsonArray a => a, _ => [] };
                if (key != null) return n is JsonObject o && o.ContainsKey(key) ? [o[key]] : [];
                var i = int.Parse(index!, CultureInfo.InvariantCulture);
                if (n is JsonArray arr) { if (i < 0) i += arr.Count; return i >= 0 && i < arr.Count ? [arr[i]] : []; }
                return [];
            }).ToList();
        }
        var results = current.ToList();
        if (results.Count == 0) return "No match.";
        return results.Count == 1 ? FormatJson(results[0], "2") : FormatJson(new JsonArray(results.Select(r => r?.DeepClone()).ToArray()), "2");
    }

    private static IEnumerable<JsonNode?> Descend(JsonNode? n)
    {
        yield return n;
        IEnumerable<JsonNode?> children = n switch { JsonObject o => o.Select(p => p.Value), JsonArray a => a.AsEnumerable(), _ => [] };
        foreach (var c in children)
            foreach (var d in Descend(c)) yield return d;
    }

    public static string JsonDiff(JsonNode? left, JsonNode? right)
    {
        var lines = new List<string>();
        void Walk(JsonNode? a, JsonNode? b, string path)
        {
            if (a is JsonObject oa && b is JsonObject ob)
            {
                foreach (var key in oa.Select(p => p.Key).Union(ob.Select(p => p.Key)))
                {
                    var p = path + (Regex.IsMatch(key, @"^[A-Za-z_$][\w$]*$") ? "." + key : $"[\"{key}\"]");
                    if (!ob.ContainsKey(key)) lines.Add($"- {p}: {Short(oa[key])}");
                    else if (!oa.ContainsKey(key)) lines.Add($"+ {p}: {Short(ob[key])}");
                    else Walk(oa[key], ob[key], p);
                }
            }
            else if (a is JsonArray aa && b is JsonArray ab)
            {
                for (var i = 0; i < Math.Max(aa.Count, ab.Count); i++)
                {
                    var p = $"{path}[{i}]";
                    if (i >= ab.Count) lines.Add($"- {p}: {Short(aa[i])}");
                    else if (i >= aa.Count) lines.Add($"+ {p}: {Short(ab[i])}");
                    else Walk(aa[i], ab[i], p);
                }
            }
            else if (!JsonNode.DeepEquals(a, b)) lines.Add($"~ {path}: {Short(a)} -> {Short(b)}");
        }
        Walk(left, right, "$");
        return lines.Count == 0 ? "No differences." : string.Join("\n", lines);
    }

    private static string Short(JsonNode? n)
    {
        var s = n?.ToJsonString(Relaxed) ?? "null";
        return s.Length > 120 ? s[..117] + "..." : s;
    }

    private static string CsvToJson(Table t, bool types)
    {
        var array = new JsonArray();
        foreach (var row in t.Rows)
        {
            var o = new JsonObject();
            for (var i = 0; i < t.Header.Count; i++)
            {
                var v = i < row.Count ? row[i] : "";
                o[t.Header[i]] = types ? Typed(v) : JsonValue.Create(v);
            }
            array.Add(o);
        }
        return FormatJson(array, "2");
    }

    private static JsonNode? Typed(string v)
    {
        if (v.Length == 0) return null;
        if (v is "true" or "false") return JsonValue.Create(v == "true");
        if (Regex.IsMatch(v, @"^-?(0|[1-9]\d{0,14})$")) return JsonValue.Create(long.Parse(v, CultureInfo.InvariantCulture));
        if (Regex.IsMatch(v, @"^-?(0|[1-9]\d*)\.\d+$") && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return JsonValue.Create(d);
        return JsonValue.Create(v);
    }

    // ---------- CSV ----------

    private static char DelimiterChar(string name) => name switch { "semicolon" => ';', "tab" => '\t', "pipe" => '|', _ => ',' };

    private static string ValidateCsv(string s, string delimiter)
    {
        var d = Table.Detect(s, delimiter);
        var (rows, unclosed) = Table.ParseRaw(s, d);
        var problems = new List<string>();
        if (unclosed) problems.Add("A quoted value is never closed.");
        if (rows.Count > 0)
        {
            var width = rows[0].Count;
            var dupes = rows[0].GroupBy(h => h).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (dupes.Count > 0) problems.Add("Repeated column names: " + string.Join(", ", dupes));
            if (rows[0].Any(h => h.Trim().Length == 0)) problems.Add("Some column names are empty.");
            for (var i = 1; i < rows.Count; i++)
                if (rows[i].Count != width) problems.Add($"Row {i + 1} has {rows[i].Count} values, the header has {width}.");
        }
        var head = $"Delimiter: {Table.Name(d)}, {Math.Max(0, rows.Count - 1)} rows, {(rows.Count > 0 ? rows[0].Count : 0)} columns.";
        return problems.Count == 0 ? "Valid CSV. " + head : head + "\n" + string.Join("\n", problems.Take(200)) + (problems.Count > 200 ? $"\n...and {problems.Count - 200} more" : "");
    }

    // ---------- XML ----------

    private static XmlReaderSettings SafeXml() => new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 1024 };

    private static XDocument LoadXml(string s)
    {
        try
        {
            using var reader = XmlReader.Create(new StringReader(s), SafeXml());
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException e) { throw new ToolException($"Invalid XML at line {e.LineNumber}, position {e.LinePosition}: {e.Message}"); }
    }

    public static string FormatXml(string s, string indent, bool minify)
    {
        var doc = LoadXml(s);
        foreach (var t in doc.DescendantNodes().OfType<XText>().Where(t => t is not XCData && string.IsNullOrWhiteSpace(t.Value)).ToList()) t.Remove();
        var settings = new XmlWriterSettings
        {
            OmitXmlDeclaration = doc.Declaration == null,
            Indent = !minify,
            IndentChars = indent switch { "tab" => "\t", "4" => "    ", _ => "  " },
            NewLineHandling = NewLineHandling.None,
        };
        var sb = new StringBuilder();
        using (var w = XmlWriter.Create(sb, settings)) doc.Save(w);
        var text = sb.ToString();
        // XmlWriter over a StringBuilder always claims utf-16; keep the input's own declaration instead.
        if (doc.Declaration != null) text = Regex.Replace(text, @"^<\?xml[^>]*\?>", doc.Declaration.ToString());
        return text;
    }

    private static string ValidateXml(string s)
    {
        try
        {
            var doc = LoadXml(s);
            return $"Well-formed XML. Root <{doc.Root?.Name}>, {doc.Descendants().Count()} elements.";
        }
        catch (ToolException e) { return e.Message; }
    }

    // ---------- files ----------

    private static async Task<ToolResult> CompareFiles(IReadOnlyList<string> files, CancellationToken ct)
    {
        if (files.Count != 2) throw new ToolException("Pick exactly two files.");
        var a = new FileInfo(files[0]);
        var b = new FileInfo(files[1]);
        var ha = Convert.ToHexString(await SecurityTools.HashFileAsync(a.FullName, "sha256", ct));
        var hb = Convert.ToHexString(await SecurityTools.HashFileAsync(b.FullName, "sha256", ct));
        if (ha == hb) return ToolResult.OfText($"The files are identical ({a.Length:N0} bytes).");
        var sb = new StringBuilder($"The files differ.\n{a.Name}: {a.Length:N0} bytes\n{b.Name}: {b.Length:N0} bytes");
        if (a.Length < 5_000_000 && b.Length < 5_000_000 && LooksLikeText(a.FullName) && LooksLikeText(b.FullName))
            sb.Append("\n\n").Append(Diff.Unified(await File.ReadAllTextAsync(a.FullName, ct), await File.ReadAllTextAsync(b.FullName, ct), false));
        else
        {
            await using var sa = a.OpenRead();
            await using var sb2 = b.OpenRead();
            long pos = 0;
            int x, y;
            while ((x = sa.ReadByte()) == (y = sb2.ReadByte()) && x != -1) pos++;
            sb.Append($"\nFirst difference at byte {pos:N0}.");
        }
        return ToolResult.OfText(sb.ToString());
    }

    private static bool LooksLikeText(string path)
    {
        var buffer = new byte[8192];
        using var s = File.OpenRead(path);
        var n = s.Read(buffer);
        return !buffer.AsSpan(0, n).Contains((byte)0);
    }
}

/// <summary>A parsed CSV: a header row and data rows.</summary>
public sealed class Table(List<string> header, List<List<string>> rows)
{
    public List<string> Header { get; } = header;
    public List<List<string>> Rows { get; } = rows;

    public static char Detect(string text, string delimiter)
    {
        if (delimiter == "\\t" || delimiter.Equals("tab", StringComparison.OrdinalIgnoreCase)) return '\t';
        if (delimiter.Length == 1) return delimiter[0];
        var first = text.TrimStart('\uFEFF').Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "";
        return new[] { ',', ';', '\t', '|' }.OrderByDescending(c => first.Count(x => x == c)).First();
    }

    public static string Name(char d) => d switch { ',' => "comma", ';' => "semicolon", '\t' => "tab", '|' => "pipe", _ => $"'{d}'" };

    public static (List<List<string>> Rows, bool Unclosed) ParseRaw(string text, char d)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        text = text.TrimStart('\uFEFF');
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') inQuotes = false;
                else cell.Append(c);
            }
            else if (c == '"' && cell.Length == 0) inQuotes = true;
            else if (c == d) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') { }
            else if (c is '\n' or '\r')
            {
                row.Add(cell.ToString()); cell.Clear();
                if (!(row.Count == 1 && row[0].Length == 0)) rows.Add(row);
                row = [];
            }
            else cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
        return (rows, inQuotes);
    }

    public static Table FromCsv(string text, string delimiter)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new ToolException("Paste some CSV first.");
        var (rows, _) = ParseRaw(text, Detect(text, delimiter));
        return new Table(rows[0], rows.Skip(1).ToList());
    }

    public static Table FromCsv(string text, char delimiter) => FromCsv(text, delimiter.ToString());

    public int Index(string column)
    {
        var i = Header.FindIndex(h => string.Equals(h.Trim(), column.Trim(), StringComparison.OrdinalIgnoreCase));
        if (i < 0 && int.TryParse(column, out var n) && n >= 1 && n <= Header.Count) i = n - 1;
        return i >= 0 ? i : throw new ToolException($"No column \"{column}\". Columns: {string.Join(", ", Header)}");
    }

    private static string Cell(List<string> row, int i) => i < row.Count ? row[i] : "";

    public string Write(char d)
    {
        string Q(string c) => d == '\t' ? c.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')
            : c.IndexOfAny([d, '"', '\r', '\n']) >= 0 || c != c.Trim() && c.Length > 0 && d != ',' ? "\"" + c.Replace("\"", "\"\"") + "\"" : c;
        var sb = new StringBuilder();
        foreach (var r in new[] { Header }.Concat(Rows)) sb.Append(string.Join(d, r.Select(Q))).Append("\r\n");
        return sb.ToString();
    }

    public string Render(string style)
    {
        var all = new[] { Header }.Concat(Rows).Select(r => Enumerable.Range(0, Header.Count).Select(i => Cell(r, i)).ToList()).ToList();
        if (style == "html")
        {
            static string E(string s) => System.Net.WebUtility.HtmlEncode(s);
            return "<table>\n  <thead><tr>" + string.Concat(Header.Select(h => $"<th>{E(h)}</th>")) + "</tr></thead>\n  <tbody>\n" +
                string.Concat(Rows.Select(r => "    <tr>" + string.Concat(Enumerable.Range(0, Header.Count).Select(i => $"<td>{E(Cell(r, i))}</td>")) + "</tr>\n")) +
                "  </tbody>\n</table>";
        }
        if (style == "markdown") all = all.Select(r => r.Select(c => c.Replace("|", "\\|").Replace("\n", " ")).ToList()).ToList();
        var widths = Enumerable.Range(0, Header.Count).Select(i => Math.Max(3, all.Max(r => r[i].Length))).ToList();
        var sb = new StringBuilder();
        for (var n = 0; n < all.Count; n++)
        {
            var cells = all[n].Select((c, i) => c.PadRight(widths[i]));
            sb.Append(style == "markdown" ? "| " + string.Join(" | ", cells) + " |" : string.Join("  ", cells).TrimEnd()).Append('\n');
            if (n == 0) sb.Append(style == "markdown" ? "| " + string.Join(" | ", widths.Select(w => new string('-', w))) + " |" : string.Join("  ", widths.Select(w => new string('-', w)))).Append('\n');
        }
        return sb.ToString().TrimEnd();
    }

    public string Analyze()
    {
        var sb = new StringBuilder($"Rows: {Rows.Count}\nColumns: {Header.Count}\n");
        for (var i = 0; i < Header.Count; i++)
        {
            var values = Rows.Select(r => Cell(r, i)).ToList();
            var filled = values.Where(v => v.Trim().Length > 0).ToList();
            var numbers = filled.Select(v => double.TryParse(v.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (double?)null).ToList();
            sb.Append($"\n{Header[i]}: {filled.Count} filled, {values.Count - filled.Count} empty, {filled.Distinct().Count()} unique");
            if (filled.Count > 0 && numbers.All(n => n.HasValue))
            {
                var ns = numbers.Select(n => n!.Value).ToList();
                sb.Append(FormattableString.Invariant($", numbers: min {ns.Min():G6}, max {ns.Max():G6}, average {ns.Average():G6}, sum {ns.Sum():G10}"));
            }
            else if (filled.Count > 0)
            {
                var top = filled.GroupBy(v => v).OrderByDescending(g => g.Count()).First();
                sb.Append($", most common: \"{top.Key}\" ({top.Count()})");
            }
        }
        return sb.ToString();
    }

    public Table Clean(bool trim, bool emptyRows, bool duplicates)
    {
        IEnumerable<List<string>> rows = Rows;
        var header = Header;
        if (trim) { header = header.Select(h => h.Trim()).ToList(); rows = rows.Select(r => r.Select(c => c.Trim()).ToList()); }
        if (emptyRows) rows = rows.Where(r => r.Any(c => c.Trim().Length > 0));
        if (duplicates) rows = rows.DistinctBy(r => string.Join('\u0001', r));
        return new Table(header, rows.ToList());
    }

    public string Duplicates(string column, string action)
    {
        Func<List<string>, string> key = column.Trim().Length == 0 ? r => string.Join('\u0001', r) : Key(Index(column));
        if (action == "remove") return new Table(Header, Rows.DistinctBy(key).ToList()).Write(',');
        var groups = Rows.Select((r, i) => (r, i)).GroupBy(x => key(x.r)).Where(g => g.Count() > 1).ToList();
        return groups.Count == 0 ? "No duplicate rows." :
            string.Join("\n", groups.Select(g => $"Rows {string.Join(", ", g.Select(x => x.i + 2))}: {string.Join(", ", g.First().r)}"));
    }

    private static Func<List<string>, string> Key(int i) => r => Cell(r, i).Trim().ToLowerInvariant();

    public string Missing()
    {
        var lines = new List<string>();
        for (var n = 0; n < Rows.Count; n++)
        {
            var empty = Enumerable.Range(0, Header.Count).Where(i => Cell(Rows[n], i).Trim().Length == 0).Select(i => Header[i]).ToList();
            if (empty.Count > 0) lines.Add($"Row {n + 2}: {string.Join(", ", empty)}");
        }
        var perColumn = Enumerable.Range(0, Header.Count).Select(i => (Header[i], Rows.Count(r => Cell(r, i).Trim().Length == 0))).Where(x => x.Item2 > 0);
        return lines.Count == 0 ? "No missing values." :
            "Empty cells per column: " + string.Join(", ", perColumn.Select(x => $"{x.Item1} ({x.Item2})")) + "\n\n" + string.Join("\n", lines);
    }

    public Table SortFilter(string sortBy, bool descending, string filterColumn, string contains)
    {
        IEnumerable<List<string>> rows = Rows;
        if (contains.Length > 0)
        {
            if (filterColumn.Trim().Length == 0) rows = rows.Where(r => r.Any(c => c.Contains(contains, StringComparison.OrdinalIgnoreCase)));
            else { var f = Index(filterColumn); rows = rows.Where(r => Cell(r, f).Contains(contains, StringComparison.OrdinalIgnoreCase)); }
        }
        if (sortBy.Trim().Length > 0)
        {
            var i = Index(sortBy);
            var allNumbers = Rows.All(r => Cell(r, i).Trim().Length == 0 || double.TryParse(Cell(r, i), NumberStyles.Float, CultureInfo.InvariantCulture, out _));
            rows = allNumbers
                ? (descending ? rows.OrderByDescending(r => Num(Cell(r, i))) : rows.OrderBy(r => Num(Cell(r, i))))
                : (descending ? rows.OrderByDescending(r => Cell(r, i), new TextTools.NaturalComparer(true)) : rows.OrderBy(r => Cell(r, i), new TextTools.NaturalComparer(true)));
        }
        return new Table(Header, rows.ToList());
    }

    private static double Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NegativeInfinity;

    public Table MergeColumns(string columns, string separator, string name, bool keep)
    {
        var idx = columns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Index).ToList();
        if (idx.Count < 2) throw new ToolException("Name at least two columns to merge.");
        var keepIdx = Enumerable.Range(0, Header.Count).Where(i => keep || !idx.Contains(i)).ToList();
        var header = keepIdx.Select(i => Header[i]).Append(name).ToList();
        var rows = Rows.Select(r => keepIdx.Select(i => Cell(r, i)).Append(string.Join(separator, idx.Select(i => Cell(r, i)).Where(v => v.Length > 0))).ToList()).ToList();
        return new Table(header, rows);
    }

    public Table SplitColumn(string column, string separator)
    {
        if (separator.Length == 0) throw new ToolException("Say what to split on.");
        var c = Index(column);
        var parts = Rows.Select(r => Cell(r, c).Split(separator)).ToList();
        var n = Math.Max(1, parts.Count == 0 ? 1 : parts.Max(p => p.Length));
        var header = Header.Take(c).Concat(Enumerable.Range(1, n).Select(i => $"{Header[c]}_{i}")).Concat(Header.Skip(c + 1)).ToList();
        var rows = Rows.Select((r, k) => r.Take(c).Concat(Enumerable.Range(0, n).Select(i => i < parts[k].Length ? parts[k][i] : "")).Concat(r.Skip(c + 1)).ToList()).ToList();
        return new Table(header, rows);
    }
}

public static class Sql
{
    private static readonly string[] Keywords =
        ["SELECT", "FROM", "WHERE", "AND", "OR", "NOT", "IN", "IS", "NULL", "AS", "ON", "JOIN", "LEFT", "RIGHT", "INNER", "OUTER", "FULL", "CROSS",
         "GROUP", "BY", "ORDER", "HAVING", "LIMIT", "OFFSET", "UNION", "ALL", "DISTINCT", "INSERT", "INTO", "VALUES", "UPDATE", "SET", "DELETE",
         "CREATE", "TABLE", "ALTER", "DROP", "INDEX", "PRIMARY", "KEY", "FOREIGN", "REFERENCES", "CASE", "WHEN", "THEN", "ELSE", "END", "LIKE",
         "BETWEEN", "EXISTS", "WITH", "DESC", "ASC", "COUNT", "SUM", "AVG", "MIN", "MAX", "RETURNING", "DEFAULT", "INTEGER", "TEXT", "REAL"];

    private static readonly string[] Breaks =
        ["SELECT", "FROM", "WHERE", "GROUP BY", "ORDER BY", "HAVING", "LIMIT", "OFFSET", "UNION ALL", "UNION", "INSERT INTO", "VALUES", "UPDATE",
         "SET", "DELETE FROM", "LEFT JOIN", "RIGHT JOIN", "INNER JOIN", "FULL JOIN", "CROSS JOIN", "JOIN", "WITH", "RETURNING"];

    /// <summary>Tokens: strings, quoted names, comments, words, numbers, symbols. Strings and comments are never touched.</summary>
    private static List<string> Tokens(string sql) =>
        Regex.Matches(sql, @"'(?:[^']|'')*'|""(?:[^""]|"""")*""|`[^`]*`|\[[^\]]*\]|--[^\n]*|/\*.*?\*/|\w+|<=|>=|<>|!=|::|\S", RegexOptions.Singleline)
            .Select(m => m.Value).ToList();

    public static string Minify(string sql)
    {
        var tokens = Tokens(sql).Where(t => !t.StartsWith("--") && !t.StartsWith("/*")).ToList();
        var sb = new StringBuilder();
        for (var i = 0; i < tokens.Count; i++)
        {
            if (i > 0 && IsWordy(tokens[i - 1]) && IsWordy(tokens[i])) sb.Append(' ');
            sb.Append(tokens[i]);
        }
        return sb.ToString();
    }

    private static bool IsWordy(string t) => char.IsLetterOrDigit(t[0]) || t[0] is '_' or '\'' or '"' or '`' or '[' or '@' or '$';

    public static string Format(string sql, bool upper)
    {
        var tokens = Tokens(sql);
        var sb = new StringBuilder();
        var depth = 0;
        var lineStart = true;
        for (var i = 0; i < tokens.Count; i++)
        {
            var t = tokens[i];
            var word = Keywords.Contains(t, StringComparer.OrdinalIgnoreCase) ? (upper ? t.ToUpperInvariant() : t.ToLowerInvariant()) : t;
            var two = i + 1 < tokens.Count ? (t + " " + tokens[i + 1]).ToUpperInvariant() : "";
            var isBreak = Breaks.Contains(two) || Breaks.Contains(t.ToUpperInvariant()) && !(t.ToUpperInvariant() == "JOIN" && i > 0 && Breaks.Contains((tokens[i - 1] + " JOIN").ToUpperInvariant()));
            if (t.StartsWith("--")) { sb.Append(' ').Append(t).Append('\n').Append(new string(' ', depth * 2)); lineStart = true; continue; }
            if (isBreak && sb.Length > 0) { sb.Append('\n').Append(new string(' ', depth * 2)); lineStart = true; }
            if (t == "(") depth++;
            if (t == ")") depth = Math.Max(0, depth - 1);
            if (t == ";") { sb.Append(";\n\n"); lineStart = true; continue; }
            if (!lineStart && t is not ("," or ")" or ".") && !(i > 0 && tokens[i - 1] is "(" or ".")) sb.Append(' ');
            sb.Append(word);
            lineStart = false;
            if (t == "," && depth == 0) { sb.Append('\n').Append("  "); lineStart = true; }
        }
        return Regex.Replace(sb.ToString(), @"[ \t]+\n", "\n").Trim();
    }

    public static string InClause(string s, bool quote)
    {
        var items = s.Split(['\n', ',', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        if (items.Count == 0) throw new ToolException("Add one value per line.");
        return "IN (" + string.Join(", ", items.Select(v => quote ? "'" + v.Replace("'", "''") + "'" : v)) + ")";
    }

    public static string Name(string n) => Regex.IsMatch(n, @"^[A-Za-z_][A-Za-z0-9_]*$") ? n : "\"" + n.Replace("\"", "\"\"") + "\"";

    public static string Inserts(Table t, string table, bool create)
    {
        if (t.Header.Count == 0) throw new ToolException("No columns found.");
        var types = Enumerable.Range(0, t.Header.Count).Select(i =>
        {
            var vals = t.Rows.Select(r => i < r.Count ? r[i].Trim() : "").Where(v => v.Length > 0).ToList();
            if (vals.Count > 0 && vals.All(v => Regex.IsMatch(v, @"^-?\d{1,18}$"))) return "INTEGER";
            if (vals.Count > 0 && vals.All(v => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _) && Regex.IsMatch(v, @"^-?[\d.eE+-]+$"))) return "REAL";
            return "TEXT";
        }).ToList();
        var sb = new StringBuilder();
        var cols = string.Join(", ", t.Header.Select(Name));
        if (create) sb.Append($"CREATE TABLE {Name(table)} (\n  ").Append(string.Join(",\n  ", t.Header.Select((h, i) => $"{Name(h)} {types[i]}"))).Append("\n);\n\n");
        foreach (var r in t.Rows)
        {
            var values = Enumerable.Range(0, t.Header.Count).Select(i =>
            {
                var v = i < r.Count ? r[i] : "";
                if (v.Trim().Length == 0) return "NULL";
                return types[i] == "TEXT" ? "'" + v.Replace("'", "''") + "'" : v.Trim();
            });
            sb.Append($"INSERT INTO {Name(table)} ({cols}) VALUES ({string.Join(", ", values)});\n");
        }
        return sb.ToString().TrimEnd();
    }
}

/// <summary>Line diff by longest common subsequence, printed in unified style with 3 lines of context.</summary>
public static class Diff
{
    public sealed record Line(char Kind, string Text, int Old, int New);

    public static List<Line> Lines(IReadOnlyList<string> a, IReadOnlyList<string> b, Func<string, string> key)
    {
        int start = 0, endA = a.Count, endB = b.Count;
        while (start < endA && start < endB && key(a[start]) == key(b[start])) start++;
        while (endA > start && endB > start && key(a[endA - 1]) == key(b[endB - 1])) { endA--; endB--; }
        int n = endA - start, m = endB - start;
        if ((long)n * m > 25_000_000) throw new ToolException("These texts are too different and too long to compare line by line.");
        var lcs = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                lcs[i, j] = key(a[start + i]) == key(b[start + j]) ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        var result = new List<Line>();
        for (var k = 0; k < start; k++) result.Add(new(' ', a[k], k + 1, k + 1));
        int x = 0, y = 0;
        while (x < n || y < m)
        {
            if (x < n && y < m && key(a[start + x]) == key(b[start + y])) { result.Add(new(' ', a[start + x], start + x + 1, start + y + 1)); x++; y++; }
            else if (x < n && (y == m || lcs[x + 1, y] >= lcs[x, y + 1])) { result.Add(new('-', a[start + x], start + x + 1, 0)); x++; }
            else { result.Add(new('+', b[start + y], 0, start + y + 1)); y++; }
        }
        for (var k = 0; k < a.Count - endA; k++) result.Add(new(' ', a[endA + k], endA + k + 1, endB + k + 1));
        return result;
    }

    public static string Unified(string left, string right, bool ignoreWhitespace)
    {
        var a = TextTools.SplitLines(left);
        var b = TextTools.SplitLines(right);
        Func<string, string> key = ignoreWhitespace ? s => Regex.Replace(s, @"\s+", "") : s => s;
        var lines = Lines(a, b, key);
        var added = lines.Count(l => l.Kind == '+');
        var removed = lines.Count(l => l.Kind == '-');
        if (added + removed == 0) return "No differences.";
        var show = new bool[lines.Count];
        for (var i = 0; i < lines.Count; i++)
            if (lines[i].Kind != ' ')
                for (var k = Math.Max(0, i - 3); k <= Math.Min(lines.Count - 1, i + 3); k++) show[k] = true;
        var sb = new StringBuilder($"{removed} removed, {added} added\n");
        for (var i = 0; i < lines.Count; i++)
        {
            if (!show[i]) { if (i > 0 && show[i - 1]) sb.Append("...\n"); continue; }
            if (i == 0 || !show[i - 1])
            {
                var first = lines[i];
                sb.Append($"@@ line {(first.Old > 0 ? first.Old : first.New)} @@\n");
            }
            sb.Append(lines[i].Kind).Append(' ').Append(lines[i].Text).Append('\n');
        }
        return sb.ToString().TrimEnd();
    }
}

/// <summary>TypeScript interfaces from a JSON sample. Arrays of objects merge their keys; keys missing somewhere become optional.</summary>
public static class TypeScript
{
    public static string From(JsonNode? root, string name)
    {
        var interfaces = new List<string>();
        var used = new HashSet<string>();
        var rootType = TypeOf(root, Pascal(name), interfaces, used);
        if (root is not JsonObject) interfaces.Add($"export type {Pascal(name)} = {rootType};");
        return string.Join("\n\n", interfaces);
    }

    private static string Pascal(string s)
    {
        var p = TextTools.JoinWords(s, "", w => char.ToUpperInvariant(w[0]) + w[1..], w => char.ToUpperInvariant(w[0]) + w[1..]);
        if (p.Length == 0) return "Item";
        return char.IsDigit(p[0]) ? "T" + p : p;
    }

    private static string TypeOf(JsonNode? node, string name, List<string> interfaces, HashSet<string> used) => node switch
    {
        null => "null",
        JsonObject o => Interface([o], name, interfaces, used),
        JsonArray a => ArrayType(a, name, interfaces, used),
        JsonValue v => v.GetValueKind() switch
        {
            JsonValueKind.String => "string",
            JsonValueKind.Number => "number",
            JsonValueKind.True or JsonValueKind.False => "boolean",
            _ => "unknown",
        },
        _ => "unknown",
    };

    private static string ArrayType(JsonArray a, string name, List<string> interfaces, HashSet<string> used)
    {
        var item = name.EndsWith('s') && name.Length > 1 ? name[..^1] : name + "Item";
        var objects = a.OfType<JsonObject>().ToList();
        var types = new List<string>();
        if (objects.Count > 0) types.Add(Interface(objects, item, interfaces, used));
        types.AddRange(a.Where(x => x is not JsonObject).Select(x => TypeOf(x, item, interfaces, used)));
        var distinct = types.Distinct().ToList();
        if (distinct.Count == 0) return "unknown[]";
        return distinct.Count == 1 ? distinct[0] + "[]" : "(" + string.Join(" | ", distinct) + ")[]";
    }

    private static string Interface(List<JsonObject> samples, string name, List<string> interfaces, HashSet<string> used)
    {
        var unique = name;
        for (var n = 2; !used.Add(unique); n++) unique = name + n;
        var keys = samples.SelectMany(o => o.Select(p => p.Key)).Distinct().ToList();
        var lines = new List<string>();
        foreach (var key in keys)
        {
            var present = samples.Where(o => o.ContainsKey(key)).ToList();
            var optional = present.Count < samples.Count;
            var nested = present.Select(o => o[key]).ToList();
            string type;
            if (nested.All(v => v is JsonObject)) type = Interface(nested.Cast<JsonObject>().ToList(), Pascal(key), interfaces, used);
            else type = string.Join(" | ", nested.Select(v => TypeOf(v, Pascal(key), interfaces, used)).Distinct());
            var prop = Regex.IsMatch(key, @"^[A-Za-z_$][\w$]*$") ? key : JsonSerializer.Serialize(key);
            lines.Add($"  {prop}{(optional ? "?" : "")}: {type};");
        }
        interfaces.Add($"export interface {unique} {{\n{string.Join("\n", lines)}\n}}");
        return unique;
    }
}
