using Tools.Core.Toolkit;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class DataToolsTests
{
    private readonly ToolCatalog _catalog = EngineRegistry.CreateTools();

    private async Task<string> Run(string id, string text, params (string Key, string Value)[] values) =>
        (await _catalog.Get(id).RunAsync(new ToolRequest(text, null, values.ToDictionary(v => v.Key, v => v.Value)))).Text!;

    [Fact]
    public async Task Json_format_minify_sort()
    {
        Assert.Equal("{\n    \"a\": [\n        1\n    ]\n}", await Run("json-formatter", "{\"a\":[1]}", ("indent", "4")));
        Assert.Equal("{\"a\":\"é\",\"b\":2}", await Run("json-minifier", "{ \"a\": \"é\", // note\n \"b\": 2, }"));
        Assert.Equal("{\n  \"a\": {\n    \"x\": 1,\n    \"y\": 2\n  },\n  \"b\": 1\n}", await Run("json-sort-keys", "{\"b\":1,\"a\":{\"y\":2,\"x\":1}}"));
        await Assert.ThrowsAsync<ToolException>(() => Run("json-formatter", "{bad"));
        Assert.StartsWith("Invalid JSON at line 2", await Run("json-validator", "{\n  \"a\": }"));
        Assert.Equal("Valid JSON (array, 3 items)", await Run("json-validator", "[1,2,3]"));
    }

    [Fact]
    public async Task Json_flatten_round_trip()
    {
        const string json = """{"a":{"b":[1,{"c":true}]},"d":"x"}""";
        var flat = await Run("json-flatten", json);
        Assert.Contains("\"a.b.1.c\": true", flat);
        Assert.Equal(await Run("json-minifier", json), await Run("json-minifier", await Run("json-unflatten", flat)));
    }

    [Fact]
    public async Task Json_path_and_diff()
    {
        const string json = """{"items":[{"name":"a","id":1},{"name":"b","id":2,"sub":{"id":3}}]}""";
        Assert.Equal("[\n  \"a\",\n  \"b\"\n]", await Run("json-path", json, ("path", "$.items[*].name")));
        Assert.Equal("\"b\"", await Run("json-path", json, ("path", "$.items[-1]['name']")));
        Assert.Equal("[\n  1,\n  2,\n  3\n]", await Run("json-path", json, ("path", "$..id")));
        Assert.Equal("No match.", await Run("json-path", json, ("path", "$.nope")));
        await Assert.ThrowsAsync<ToolException>(() => Run("json-path", json, ("path", "items")));

        var diff = await Run("json-diff", """{"a":1,"b":[1,2],"c":"x"}""", ("other", """{"a":2,"b":[1],"d":null}"""));
        Assert.Contains("~ $.a: 1 -> 2", diff);
        Assert.Contains("- $.b[1]: 2", diff);
        Assert.Contains("- $.c: \"x\"", diff);
        Assert.Contains("+ $.d: null", diff);
    }

    [Fact]
    public async Task Json_to_typescript()
    {
        var ts = await Run("json-to-typescript", """{"id":1,"tags":["x"],"users":[{"name":"a"},{"name":"b","age":3}]}""", ("name", "api response"));
        Assert.Contains("export interface ApiResponse {", ts);
        Assert.Contains("  tags: string[];", ts);
        Assert.Contains("  users: User[];", ts);
        Assert.Contains("  age?: number;", ts);
    }

    [Fact]
    public async Task Csv_conversions()
    {
        const string csv = "name;age\nAnn;30\n\"Bo; Jr\";4\n";
        Assert.Equal("name\tage\r\nAnn\t30\r\nBo; Jr\t4\r\n", await Run("csv-to-tsv", csv));
        Assert.Equal("name,age\r\nAnn,30\r\nBo; Jr,4\r\n", await Run("csv-delimiter-converter", csv, ("to", "comma")));
        var json = await Run("csv-to-json", csv, ("types", "true"));
        Assert.Contains("\"age\": 30", json);
        Assert.Contains("\"name\": \"Bo; Jr\"", json);
        Assert.Equal("a,b\r\n1,2\r\n", await Run("tsv-to-csv", "a\tb\n1\t2"));
    }

    [Fact]
    public async Task Csv_tables_and_checks()
    {
        const string csv = "name,age\nAnn,30\nBob,\nAnn,30\n";
        Assert.Equal("| name | age |\n| ---- | --- |\n| Ann  | 30  |\n| Bob  |     |\n| Ann  | 30  |", await Run("csv-formatter", csv));
        var report = await Run("csv-analyzer", csv);
        Assert.Contains("Rows: 3", report);
        Assert.Contains("age: 2 filled, 1 empty, 1 unique, numbers: min 30", report);
        Assert.Equal("name,age\r\nAnn,30\r\nBob,\r\n", await Run("csv-duplicates", csv));
        Assert.Equal("Rows 2, 4: Ann, 30", await Run("csv-duplicates", csv, ("action", "show")));
        Assert.Contains("Row 3: age", await Run("csv-missing", csv));
        Assert.Contains("Row 3 has 1 values", await Run("csv-validator", "a,b\n1,2\n3\n"));
        Assert.Contains("never closed", await Run("csv-validator", "a,b\n\"1,2\n"));
        Assert.StartsWith("Valid CSV", await Run("csv-validator", csv));
    }

    [Fact]
    public async Task Csv_sort_filter_merge_split()
    {
        const string csv = "first,last,n\nb,y,10\na,x,9\nc,z,100\n";
        Assert.Equal("first,last,n\r\nc,z,100\r\nb,y,10\r\na,x,9\r\n", await Run("csv-sort-filter", csv, ("sortBy", "n"), ("descending", "true")));
        Assert.Equal("first,last,n\r\nb,y,10\r\n", await Run("csv-sort-filter", csv, ("filterColumn", "last"), ("contains", "Y")));
        Assert.Equal("n,full\r\n10,b y\r\n9,a x\r\n100,c z\r\n", await Run("csv-merge-columns", csv, ("columns", "first, last"), ("name", "full")));
        Assert.Equal("a_1,a_2,b\r\nx,y,1\r\nz,,2\r\n", await Run("csv-split-column", "a,b\nx y,1\nz,2", ("column", "a")));
        await Assert.ThrowsAsync<ToolException>(() => Run("csv-sort-filter", csv, ("sortBy", "missing")));
    }

    [Fact]
    public async Task Sql_tools()
    {
        var sql = await Run("csv-to-sql", "id,name\n1,O'Neil\n2,\n", ("table", "people"));
        Assert.Contains("CREATE TABLE people (\n  id INTEGER,\n  name TEXT\n);", sql);
        Assert.Contains("INSERT INTO people (id, name) VALUES (1, 'O''Neil');", sql);
        Assert.Contains("VALUES (2, NULL);", sql);
        Assert.Equal("IN ('a', 'b''c')", await Run("sql-in-clause", "a\nb'c\na"));
        Assert.Equal("SELECT a,b FROM t WHERE x='a  b' AND y>=2", await Run("sql-minifier", "select a, b  -- cols\n from t\n where x = 'a  b'\n and y >= 2"));
        var pretty = await Run("sql-formatter", "select a, b from t left join u on t.id = u.id where x = 1 order by a");
        Assert.Equal("SELECT a,\n  b\nFROM t\nLEFT JOIN u ON t.id = u.id\nWHERE x = 1\nORDER BY a", pretty);
    }

    [Fact]
    public async Task Yaml_and_xml()
    {
        Assert.Contains("\"b\": [", await Run("yaml-json", "a: 1\nb:\n  - x\n  - y\n"));
        Assert.Contains("a: 1", await Run("yaml-json", "{\"a\":1}", ("to", "yaml")));
        await Assert.ThrowsAsync<ToolException>(() => Run("yaml-json", "a: [1, 2", ("to", "json")));
        Assert.Equal("<a>\n  <b x=\"1\">t</b>\n  <c />\n</a>", (await Run("xml-formatter", "<a><b x='1'>t</b>   <c/></a>")).Replace("\r\n", "\n"));
        Assert.Equal("<a><b>t</b></a>", await Run("xml-formatter", "<a>\n  <b>t</b>\n</a>", ("minify", "true")));
        Assert.StartsWith("Well-formed XML. Root <a>, 2 elements", await Run("xml-validator", "<a><b/></a>"));
        Assert.Contains("Invalid XML", await Run("xml-validator", "<a><b></a>"));
        Assert.Contains("Invalid XML", await Run("xml-validator", "<!DOCTYPE x [<!ENTITY e \"boom\">]><x>&e;</x>"));
    }

    [Fact]
    public async Task Text_diff()
    {
        var diff = await Run("text-diff", "a\nb\nc\nd", ("other", "a\nB\nc\nd\ne"));
        Assert.StartsWith("1 removed, 2 added", diff);
        Assert.Contains("- b\n+ B", diff);
        Assert.Contains("+ e", diff);
        Assert.Equal("No differences.", await Run("text-diff", "a  b", ("other", "a b"), ("ignoreWhitespace", "true")));
    }

    [Fact]
    public async Task Compare_files()
    {
        var dir = Directory.CreateTempSubdirectory("tools-cmp").FullName;
        try
        {
            var a = Path.Combine(dir, "a.txt");
            var b = Path.Combine(dir, "b.txt");
            File.WriteAllText(a, "x\ny");
            File.WriteAllText(b, "x\ny");
            var tool = _catalog.Get("file-compare");
            Assert.StartsWith("The files are identical", (await tool.RunAsync(new ToolRequest(null, [a, b]))).Text);
            File.WriteAllText(b, "x\nz");
            Assert.Contains("+ z", (await tool.RunAsync(new ToolRequest(null, [a, b]))).Text);
        }
        finally { Directory.Delete(dir, true); }
    }
}
