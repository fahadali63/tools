using Tools.Core.Toolkit;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class UtilityToolsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-util").FullName;
    private readonly ToolCatalog _catalog = EngineRegistry.CreateTools();
    public void Dispose() => Temp.Delete(_dir);

    private async Task<string> Run(string id, string? text = null, params (string Key, string Value)[] values) =>
        (await _catalog.Get(id).RunAsync(new ToolRequest(text, null, values.ToDictionary(v => v.Key, v => v.Value), _dir))).Text!;

    private static readonly Dictionary<string, string> Samples = new()
    {
        ["working-days"] = "2026-12-25",
        ["world-clock"] = "UTC, Asia/Karachi",
        ["time-calculator"] = "1:30 + 2:45 - 0:15",
        ["ip-converter"] = "192.168.1.10",
        ["subnet-calculator"] = "192.168.1.10/24",
        ["cidr-splitter"] = "10.0.0.0/24",
        ["ipv6-calculator"] = "2001:db8::1/64",
        ["url-parser"] = "https://user@example.com:8080/a%20b?x=1&y=two#top",
        ["url-cleaner"] = "https://example.com/p?id=5&utm_source=x&fbclid=abc",
        ["utm-cleaner"] = "https://example.com/p?id=5&utm_source=x",
        ["query-string-parser"] = "a=1&b=hello%20world",
        ["query-string-builder"] = "a=1\nb: hello world",
        ["github-url-parser"] = "https://github.com/owner/repo/blob/main/src/app.cs#L10",
        ["user-agent"] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
        ["http-status"] = "404",
        ["mime-lookup"] = "pdf",
        ["chmod-calculator"] = "755",
        ["regex-tester"] = "Mail a@b.com or c@d.org",
        ["regex-match-extractor"] = "Mail a@b.com or c@d.org",
        ["regex-splitter"] = "a, b; c",
        ["regex-library"] = "email",
        ["cron-helper"] = "0 9 * * 1-5",
        ["semver-parser"] = "1.4.2-beta.1+build.5",
        ["curl-converter"] = "curl -X POST https://api.example.com/items -H 'Content-Type: application/json' -d '{\"a\":1}'",
        ["git-branch-name"] = "Fix the login button on Safari",
        ["curl-generator"] = "Accept: application/json",
        ["fetch-generator"] = "Accept: application/json",
        ["axios-generator"] = "Accept: application/json",
        ["httpie-generator"] = "Accept: application/json",
        ["json-schema"] = "{\"a\": [1, 2]}",
        ["ascii-table"] = "a,b\n1,2",
        ["git-commands"] = "",
    };

    [Fact]
    public async Task Every_utility_tool_runs_with_its_defaults()
    {
        var categories = new[] { UnitTools.Category, DateTools.Category, NetTools.Category, DevTools.Category };
        var tools = _catalog.All.Where(t => categories.Contains(t.Category)).ToList();
        Assert.True(tools.Count > 60, $"only {tools.Count} tools");
        foreach (var tool in tools)
        {
            var text = tool.Input == ToolInput.None ? null : Samples.GetValueOrDefault(tool.Id, "sample");
            ToolResult result;
            try { result = await tool.RunAsync(new ToolRequest(text, null, null, _dir)); }
            catch (Exception e) { throw new Xunit.Sdk.XunitException($"{tool.Id}: {e.GetType().Name}: {e.Message}"); }
            Assert.False(string.IsNullOrWhiteSpace(result.Text), tool.Id);
            Assert.DoesNotContain("NaN", result.Text);
        }
    }

    [Fact]
    public void Units_convert()
    {
        Assert.Equal(1609.344, UnitTools.Convert("length", 1, "mi", "m"), 6);
        Assert.Equal(212, UnitTools.Convert("temperature", 100, "C", "F"), 9);
        Assert.Equal(-40, UnitTools.Convert("temperature", -40, "F", "C"), 9);
        Assert.Equal(2.20462262, UnitTools.Convert("weight", 1, "kg", "lb"), 6);
        Assert.Contains("km", UnitTools.Table("length", 1000, "m"));
        Assert.Throws<ToolException>(() => UnitTools.Table("temperature", -500, "C"));
        Assert.Throws<ToolException>(() => UnitTools.Convert("length", 1, "parsec-ish", "m"));
    }

    [Fact]
    public void Dates_and_zones()
    {
        Assert.Equal((1, 2, 3), DateTools.Span(new DateTime(2024, 1, 10), new DateTime(2025, 3, 13)));
        Assert.Equal((0, 1, 0), DateTools.Span(new DateTime(2024, 1, 31), new DateTime(2024, 2, 29)));
        Assert.Equal(5, DateTools.WorkingDays(new DateTime(2026, 12, 7), new DateTime(2026, 12, 13)));
        Assert.Equal(new DateTime(2026, 12, 14), DateTools.AddWorkingDays(new DateTime(2026, 12, 11), 1));
        Assert.Equal(new DateTime(2026, 12, 31), DateTools.Date("2026-12-31"));
        Assert.Equal("in 3 hours", DateTools.Relative(DateTimeOffset.UnixEpoch.AddHours(3), DateTimeOffset.UnixEpoch));
        Assert.Equal("2 days ago", DateTools.Relative(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(2)));
        var karachi = DateTools.Zone("Asia/Karachi");
        Assert.Equal(TimeSpan.FromHours(5), karachi.GetUtcOffset(new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Throws<ToolException>(() => DateTools.Zone("Mars/Base"));
    }

    [Fact]
    public void Network_maths()
    {
        Assert.Equal(3232235786u, NetTools.ParseIPv4("192.168.1.10"));
        var report = NetTools.Subnet("192.168.1.10/26");
        Assert.Contains("192.168.1.0/26", report);
        Assert.Contains("255.255.255.192", report);
        Assert.Contains("192.168.1.63", report);
        Assert.Contains("62", report);
        Assert.Equal(["10.0.0.0/26", "10.0.0.64/26", "10.0.0.128/26", "10.0.0.192/26"], NetTools.Split("10.0.0.0/24", 26));
        Assert.Equal(["192.168.0.10/31", "192.168.0.12/30", "192.168.0.16/28", "192.168.0.32/27", "192.168.0.64/27", "192.168.0.96/30", "192.168.0.100/32"],
            NetTools.RangeToCidrs(NetTools.ParseIPv4("192.168.0.10"), NetTools.ParseIPv4("192.168.0.100")));
        Assert.Equal(["0.0.0.0/0"], NetTools.RangeToCidrs(0, uint.MaxValue));
        Assert.Contains("2001:0db8:0000:0000:0000:0000:0000:0001", NetTools.IPv6Report("2001:db8::1/64"));
        Assert.Equal("https://example.com/p?id=5", NetTools.Clean("https://example.com/p?id=5&utm_source=x&fbclid=abc", utmOnly: false));
        Assert.Contains("rwxr-xr-x", NetTools.Chmod("755"));
        Assert.Contains("4755", NetTools.Chmod("rwsr-xr-x"));
        Assert.Throws<ToolException>(() => NetTools.ParseIPv4("300.1.1.1"));
    }

    [Fact]
    public void Cron_finds_the_next_runs()
    {
        var cron = Cron.Parse("0 9 * * 1-5");
        var next = cron.Next(new DateTime(2026, 12, 4, 10, 0, 0), 3); // a Friday
        Assert.Equal([new DateTime(2026, 12, 7, 9, 0, 0), new DateTime(2026, 12, 8, 9, 0, 0), new DateTime(2026, 12, 9, 9, 0, 0)], next);
        Assert.Equal(new DateTime(2026, 12, 4, 10, 15, 0), Cron.Parse("*/15 * * * *").Next(new DateTime(2026, 12, 4, 10, 0, 0), 1)[0]);
        Assert.Equal(new DateTime(2027, 1, 1), Cron.Parse("@yearly").Next(new DateTime(2026, 12, 4), 1)[0]);
        Assert.StartsWith("At 09:00", cron.Describe());
        Assert.Throws<ToolException>(() => Cron.Parse("61 * * * *"));
        Assert.Throws<ToolException>(() => Cron.Parse("* * *"));
    }

    [Fact]
    public void Semantic_versions()
    {
        var v = SemVer.Parse("v1.4.2-beta.1+build.5");
        Assert.Equal((1, 4, 2, "beta.1", "build.5"), (v.Major, v.Minor, v.Patch, v.Pre, v.Build));
        Assert.True(SemVer.Parse("1.10.0").CompareTo(SemVer.Parse("1.9.9")) > 0);
        Assert.True(SemVer.Parse("1.0.0").CompareTo(SemVer.Parse("1.0.0-rc.1")) > 0);
        Assert.True(SemVer.Parse("1.0.0-alpha.2").CompareTo(SemVer.Parse("1.0.0-alpha.10")) < 0);
        Assert.True(SemVer.Parse("1.0.0-alpha").CompareTo(SemVer.Parse("1.0.0-alpha.1")) < 0);
        Assert.Equal("2.0.0", SemVer.Parse("1.4.2").Bump("major").ToString());
        Assert.Equal("1.4.3-0", SemVer.Parse("1.4.2").Bump("prerelease").ToString());
        Assert.Equal("1.4.2-beta.2", v.Bump("prerelease").ToString());
        Assert.True(SemVer.Satisfies(SemVer.Parse("1.9.0"), "^1.2.0"));
        Assert.False(SemVer.Satisfies(SemVer.Parse("2.0.0"), "^1.2.0"));
        Assert.True(SemVer.Satisfies(SemVer.Parse("1.4.9"), "~1.4"));
        Assert.True(SemVer.Satisfies(SemVer.Parse("1.5.0"), ">=1.0.0 <2.0.0"));
        Assert.True(SemVer.Satisfies(SemVer.Parse("3.1.0"), "^1.0.0 || 3.x"));
        Assert.Throws<ToolException>(() => SemVer.Parse("one.two"));
    }

    [Fact]
    public void Curl_commands_are_read_and_rewritten()
    {
        var http = Http.Parse("curl 'https://api.example.com/items?q=a b' \\\n  -H 'Authorization: Bearer x' --json '{\"name\":\"it'\\''s\"}'");
        Assert.Equal("POST", http.Method);
        Assert.Equal("https://api.example.com/items?q=a b", http.Url);
        Assert.Contains(("Authorization", "Bearer x"), http.Headers);
        Assert.Equal("{\"name\":\"it's\"}", http.Body);
        Assert.Contains("json=json_data", http.To("python"));
        Assert.Contains("JSON.stringify(", http.To("fetch"));
        Assert.Contains("Invoke-RestMethod", http.To("powershell"));
        Assert.Contains("it'\\''s", Http.Parse(http.To("curl")).To("curl"));
        Assert.Equal("GET", Http.Parse("curl https://example.com").Method);
        Assert.Throws<ToolException>(() => Http.Parse("wget https://example.com"));
    }

    [Fact]
    public async Task Mock_data_has_the_right_shape()
    {
        var rows = Mock.Rows("id, name, email, age, boolean", 5);
        Assert.Equal(5, rows.Count);
        Assert.All(rows, r => Assert.Equal(["id", "name", "email", "age", "boolean"], r.Select(c => c.Field)));
        Assert.Equal(6, Mock.Csv(rows).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Contains("INSERT INTO people (id, name, email, age, boolean) VALUES (1, '", Mock.Sql(rows, "people"));
        Assert.Throws<ToolException>(() => Mock.Rows("id, shoe_size", 1));
        Assert.StartsWith("[", (await Run("mock-json")).TrimStart());
    }
}
