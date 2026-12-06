using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tools.Core.Toolkit;

/// <summary>Developer helpers: regex, cron, semver, curl and request code, git, .gitignore, mock data.</summary>
public static partial class DevTools
{
    public const string Category = "Developer";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly TimeSpan RegexLimit = TimeSpan.FromSeconds(2);

    private static ToolParam Pattern(string def = @"\b\w+@\w+\.\w+\b") => new("pattern", "Pattern", ParamType.Text, def);
    private static ToolParam Flags() => new("flags", "Flags (i = ignore case, m = multiline, s = dot matches new line, x = ignore spaces)", ParamType.Text, "");

    public static Regex Build(string pattern, string flags)
    {
        var o = RegexOptions.None;
        foreach (var f in flags.ToLowerInvariant())
            o |= f switch
            {
                'i' => RegexOptions.IgnoreCase, 'm' => RegexOptions.Multiline, 's' => RegexOptions.Singleline, 'x' => RegexOptions.IgnorePatternWhitespace,
                'g' or ' ' or ',' => RegexOptions.None,
                _ => throw new ToolException($"Unknown flag '{f}'. Use i, m, s or x."),
            };
        try { return new Regex(pattern, o, RegexLimit); }
        catch (ArgumentException e) { throw new ToolException($"The pattern has a mistake: {e.Message}"); }
    }

    private static T Guard<T>(Func<T> f)
    {
        try { return f(); }
        catch (RegexMatchTimeoutException) { throw new ToolException("The pattern took too long on this text (it may backtrack badly)."); }
    }

    public static readonly (string Name, string Pattern, string Example)[] Library =
    [
        ("Email address", @"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}", "ada@example.com"),
        ("Web address", @"https?://[^\s/$.?#].[^\s]*", "https://example.com/page?x=1"),
        ("Phone (international)", @"\+?\d{1,3}[\s.-]?\(?\d{1,4}\)?[\s.-]?\d{3,4}[\s.-]?\d{3,4}", "+92 300 1234567"),
        ("IPv4 address", @"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b", "192.168.1.10"),
        ("Date (YYYY-MM-DD)", @"\b\d{4}-(?:0[1-9]|1[0-2])-(?:0[1-9]|[12]\d|3[01])\b", "2026-12-06"),
        ("Time (24h)", @"\b(?:[01]\d|2[0-3]):[0-5]\d(?::[0-5]\d)?\b", "23:59"),
        ("Hex colour", @"#(?:[0-9a-fA-F]{3}){1,2}\b", "#3b82f6"),
        ("Postcode (UK)", @"\b[A-Z]{1,2}\d[A-Z\d]? ?\d[A-Z]{2}\b", "SW1A 1AA"),
        ("ZIP code (US)", @"\b\d{5}(?:-\d{4})?\b", "90210-1234"),
        ("Credit card number shape", @"\b(?:\d[ -]*?){13,19}\b", "4111 1111 1111 1111"),
        ("Strong password (8+, upper, lower, digit, symbol)", @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[^\w\s]).{8,}$", "Str0ng!pass"),
        ("Username (3 to 16)", @"^[a-zA-Z0-9_-]{3,16}$", "fahad_63"),
        ("Slug", @"^[a-z0-9]+(?:-[a-z0-9]+)*$", "my-blog-post"),
        ("Hashtag", @"#[\p{L}\p{N}_]+", "#local"),
        ("Mention", @"@[A-Za-z0-9_]{1,30}", "@claude"),
        ("Whole number", @"^-?\d+$", "-42"),
        ("Decimal number", @"^-?\d*\.?\d+$", "3.14"),
        ("UUID", @"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b", "123e4567-e89b-12d3-a456-426614174000"),
        ("Semantic version", @"\bv?\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?\b", "1.4.0-beta.2"),
        ("HTML tag", @"<\/?[a-zA-Z][^>]*>", "<p class=\"x\">"),
        ("Duplicate word", @"\b(\w+)\s+\1\b", "the the"),
        ("Leading or trailing spaces", @"^\s+|\s+$", "  padded  "),
        ("MAC address", @"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b", "00:1A:2B:3C:4D:5E"),
        ("Pakistani CNIC", @"\b\d{5}-\d{7}-\d\b", "35202-1234567-1"),
        ("IBAN shape", @"\b[A-Z]{2}\d{2}[A-Z0-9]{11,30}\b", "GB82WEST12345698765432"),
    ];

    public static IEnumerable<ITool> All()
    {
        yield return new TextTool("regex-tester", "Regex tester", Category, (t, a) => Guard(() =>
        {
            var re = Build(a.Text("pattern"), a.Text("flags"));
            var matches = re.Matches(t);
            if (matches.Count == 0) return "No matches.";
            var sb = new StringBuilder($"{matches.Count} match{(matches.Count == 1 ? "" : "es")}\n");
            foreach (Match m in matches.Take(500))
            {
                sb.Append(CultureInfo.InvariantCulture, $"\n[{m.Index}..{m.Index + m.Length}] {m.Value}");
                for (var g = 1; g < m.Groups.Count; g++)
                    if (m.Groups[g].Success) sb.Append(CultureInfo.InvariantCulture, $"\n    {re.GroupNameFromNumber(g)}: {m.Groups[g].Value}");
            }
            var replace = a.Text("replace");
            if (replace.Length > 0) sb.Append("\n\nAfter replacing:\n").Append(re.Replace(t, replace));
            return sb.ToString();
        }), Pattern(), Flags(), new ToolParam("replace", "Replace with (optional, $1 for groups)"));
        yield return new TextTool("regex-match-extractor", "Extract regex matches", Category, (t, a) => Guard(() =>
        {
            var re = Build(a.Text("pattern"), a.Text("flags"));
            var group = a.Int("group");
            var values = re.Matches(t).Select(m => group < m.Groups.Count ? m.Groups[group].Value : m.Value);
            if (a.Bool("unique")) values = values.Distinct();
            return string.Join("\n", values);
        }), Pattern(), Flags(), new ToolParam("group", "Group (0 = whole match)", ParamType.Number, "0", Min: 0, Max: 99),
           new ToolParam("unique", "Only unique", ParamType.Bool, "false"));
        yield return new TextTool("regex-splitter", "Split text with a regex", Category, (t, a) => Guard(() =>
            string.Join("\n", Build(a.Text("pattern"), a.Text("flags")).Split(t).Where(p => !a.Bool("dropEmpty") || p.Trim().Length > 0))),
            Pattern(@"[,;]\s*"), Flags(), new ToolParam("dropEmpty", "Drop empty pieces", ParamType.Bool, "true"));
        yield return new TextTool("regex-library", "Regex library", Category, (t, _) =>
        {
            var q = t.Trim();
            var hits = Library.Where(l => q.Length == 0 || l.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            return hits.Count == 0 ? "Nothing matches that. Leave it blank to see them all." : string.Join("\n\n", hits.Select(l => $"{l.Name}\n{l.Pattern}\nMatches: {l.Example}"));
        });

        yield return new TextTool("cron-helper", "Cron expression helper", Category, (t, a) =>
        {
            var cron = Cron.Parse(t.Trim().Length == 0 ? "*/15 9-17 * * 1-5" : t);
            var from = DateTools.Now().UtcDateTime;
            var next = cron.Next(from, a.Int("count"));
            return $"{cron.Describe()}\n\nNext runs (UTC):\n" + string.Join("\n", next.Select(d => d.ToString("ddd yyyy-MM-dd HH:mm", Inv)));
        }, new ToolParam("count", "Show next runs", ParamType.Number, "5", Min: 1, Max: 50));

        yield return new TextTool("semver-parser", "Semantic version parser", Category, (t, _) =>
        {
            var v = SemVer.Parse(t);
            return Fmt.Report(("Major", v.Major.ToString(Inv)), ("Minor", v.Minor.ToString(Inv)), ("Patch", v.Patch.ToString(Inv)),
                ("Pre-release", v.Pre.Length == 0 ? "none" : v.Pre), ("Build", v.Build.Length == 0 ? "none" : v.Build), ("Stable", v.Pre.Length == 0 && v.Major > 0 ? "yes" : "no"));
        });
        yield return new GeneratorTool("semver-calculator", "Semantic version calculator", Category, a =>
        {
            var v = SemVer.Parse(a.Text("version"));
            var rows = new List<(string, string)>
            {
                ("Next patch", v.Bump("patch").ToString()), ("Next minor", v.Bump("minor").ToString()), ("Next major", v.Bump("major").ToString()),
                ("Next pre-release", v.Bump("prerelease").ToString()),
            };
            if (a.Text("compare").Trim().Length > 0)
            {
                var other = SemVer.Parse(a.Text("compare"));
                var c = v.CompareTo(other);
                rows.Add(("Compared", $"{v} is {(c < 0 ? "older than" : c > 0 ? "newer than" : "the same as")} {other}"));
            }
            if (a.Text("range").Trim().Length > 0) rows.Add(($"Fits \"{a.Text("range").Trim()}\"", SemVer.Satisfies(v, a.Text("range")) ? "yes" : "no"));
            return Fmt.Report([.. rows]);
        }, new ToolParam("version", "Version", ParamType.Text, "1.4.2"), new ToolParam("compare", "Compare with", ParamType.Text, "1.10.0"),
           new ToolParam("range", "Check a range (^1.2.0, ~1.4, >=1.0.0 <2.0.0)", ParamType.Text, "^1.2.0"));

        yield return new TextTool("curl-converter", "Convert a curl command", Category, (t, a) => Http.Parse(t).To(a.Choice("to")),
            new ToolParam("to", "Convert to", ParamType.Choice, "fetch", ["fetch", "axios", "python", "httpie", "csharp", "powershell"]));
        foreach (var (id, name, target) in new[]
                 {
                     ("curl-generator", "curl command builder", "curl"), ("fetch-generator", "fetch() code builder", "fetch"),
                     ("axios-generator", "axios code builder", "axios"), ("httpie-generator", "HTTPie command builder", "httpie"),
                 })
            yield return new TextTool(id, name, Category, (t, a) =>
            {
                var headers = TextTools.SplitLines(t).Where(l => l.Contains(':')).Select(l => (l[..l.IndexOf(':')].Trim(), l[(l.IndexOf(':') + 1)..].Trim())).ToList();
                return new Http(a.Choice("method"), NetTools.Url(a.Text("url")).AbsoluteUri, headers, a.Text("body").Length == 0 ? null : a.Text("body")).To(target);
            }, new ToolParam("method", "Method", ParamType.Choice, "GET", ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"]),
               new ToolParam("url", "Address", ParamType.Text, "https://api.example.com/items"), new ToolParam("body", "Body (optional)"));

        yield return new GeneratorTool("gitignore-generator", ".gitignore generator", Category, a =>
        {
            var picked = a.Text("templates").Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Select(s => s.ToLowerInvariant()).Distinct().ToList();
            if (picked.Count == 0) throw new ToolException($"Pick some of: {string.Join(", ", Gitignore.Keys)}.");
            var unknown = picked.Where(p => !Gitignore.ContainsKey(p)).ToList();
            if (unknown.Count > 0) throw new ToolException($"Unknown: {string.Join(", ", unknown)}. Choose from: {string.Join(", ", Gitignore.Keys)}.");
            return string.Join("\n\n", picked.Select(p => $"# {p}\n{Gitignore[p]}")) + "\n";
        }, new ToolParam("templates", $"Templates ({string.Join(", ", Gitignore.Keys)})", ParamType.Text, "dotnet, node, windows, macos, vscode"));

        yield return new TextTool("git-branch-name", "Git branch name", Category, (t, a) =>
        {
            var slug = TextTools.Slug(t);
            if (slug.Length > 50) slug = slug[..50].TrimEnd('-');
            var ticket = a.Text("ticket").Trim();
            return $"{a.Choice("type")}/{(ticket.Length > 0 ? TextTools.Slug(ticket).ToUpperInvariant() + "-" : "")}{(slug.Length == 0 ? "change" : slug)}";
        }, new ToolParam("type", "Type", ParamType.Choice, "feature", ["feature", "fix", "chore", "docs", "refactor", "hotfix", "release", "test"]),
           new ToolParam("ticket", "Ticket (optional)"));

        yield return new GeneratorTool("conventional-commit", "Conventional commit message", Category, a =>
        {
            var description = a.Text("description").Trim();
            if (description.Length == 0) throw new ToolException("Describe the change in a few words.");
            var scope = a.Text("scope").Trim();
            var breaking = a.Text("breaking").Trim();
            var head = $"{a.Choice("type")}{(scope.Length > 0 ? $"({scope})" : "")}{(breaking.Length > 0 ? "!" : "")}: {char.ToLowerInvariant(description[0])}{description[1..].TrimEnd('.')}";
            var sb = new StringBuilder(head);
            if (a.Text("body").Trim() is { Length: > 0 } body) sb.Append("\n\n").Append(body);
            if (breaking.Length > 0) sb.Append("\n\nBREAKING CHANGE: ").Append(breaking);
            if (a.Text("issue").Trim() is { Length: > 0 } issue) sb.Append("\n\nRefs: ").Append(issue);
            if (head.Length > 72) sb.Append("\n\n(Note: the first line is ").Append(head.Length).Append(" characters; 72 or fewer reads best.)");
            return sb.ToString();
        }, new ToolParam("type", "Type", ParamType.Choice, "feat", ["feat", "fix", "docs", "style", "refactor", "perf", "test", "build", "ci", "chore", "revert"]),
           new ToolParam("scope", "Scope (optional)"), new ToolParam("description", "Description", ParamType.Text, "Add dark mode"),
           new ToolParam("body", "Body (optional)"), new ToolParam("breaking", "Breaking change (optional)"), new ToolParam("issue", "Issue (optional)"));

        var fields = new ToolParam("fields", $"Fields ({string.Join(", ", Mock.Fields)})", ParamType.Text, "id, name, email, phone, city, company, date");
        var count = new ToolParam("count", "Rows", ParamType.Number, "10", Min: 1, Max: 10000);
        yield return new GeneratorTool("mock-json", "Mock JSON data", Category, a => Mock.Json(Mock.Rows(a.Text("fields"), a.Int("count"))), fields, count);
        yield return new GeneratorTool("mock-csv", "Mock CSV data", Category, a => Mock.Csv(Mock.Rows(a.Text("fields"), a.Int("count"))), fields, count);
        yield return new GeneratorTool("mock-data-generator", "Mock data generator", Category, a =>
        {
            var rows = Mock.Rows(a.Text("fields"), a.Int("count"));
            return a.Choice("format") switch { "csv" => Mock.Csv(rows), "sql" => Mock.Sql(rows, a.Text("table")), _ => Mock.Json(rows) };
        }, fields, count, new ToolParam("format", "Format", ParamType.Choice, "json", ["json", "csv", "sql"]), new ToolParam("table", "SQL table name", ParamType.Text, "people"));
        yield return new GeneratorTool("random-name", "Random names", Category, a =>
            string.Join("\n", Enumerable.Range(0, a.Int("count")).Select(_ => a.Choice("part") switch
            {
                "first" => Mock.Pick(Mock.FirstNames), "last" => Mock.Pick(Mock.LastNames), _ => $"{Mock.Pick(Mock.FirstNames)} {Mock.Pick(Mock.LastNames)}",
            })), new ToolParam("count", "How many", ParamType.Number, "10", Min: 1, Max: 1000),
            new ToolParam("part", "Names", ParamType.Choice, "full", ["full", "first", "last"]));
    }

    public static readonly Dictionary<string, string> Gitignore = new()
    {
        ["dotnet"] = "bin/\nobj/\n*.user\n*.suo\n.vs/\n*.nupkg\nTestResults/\n*.binlog",
        ["node"] = "node_modules/\nnpm-debug.log*\nyarn-error.log\n.pnpm-store/\ndist/\nbuild/\n.next/\n.nuxt/\ncoverage/\n.env\n.env.local",
        ["python"] = "__pycache__/\n*.py[cod]\n.venv/\nvenv/\nenv/\n*.egg-info/\ndist/\nbuild/\n.pytest_cache/\n.mypy_cache/\n.ipynb_checkpoints/\n.env",
        ["java"] = "*.class\ntarget/\nbuild/\n.gradle/\n*.jar\n*.war\nhs_err_pid*",
        ["android"] = "*.apk\n*.aab\n.gradle/\nlocal.properties\n/build\ncaptures/\n.cxx/\n*.keystore",
        ["go"] = "/bin/\n*.exe\n*.test\n*.out\nvendor/\ngo.work",
        ["rust"] = "/target/\n**/*.rs.bk",
        ["php"] = "/vendor/\ncomposer.phar\n.env\n.phpunit.result.cache",
        ["flutter"] = ".dart_tool/\n.packages\nbuild/\n.flutter-plugins\n.flutter-plugins-dependencies",
        ["unity"] = "[Ll]ibrary/\n[Tt]emp/\n[Oo]bj/\n[Bb]uild/\n[Ll]ogs/\n[Uu]ser[Ss]ettings/\n*.csproj\n*.sln",
        ["windows"] = "Thumbs.db\nehthumbs.db\nDesktop.ini\n$RECYCLE.BIN/",
        ["macos"] = ".DS_Store\n.AppleDouble\n.LSOverride\n._*",
        ["linux"] = "*~\n.directory\n.Trash-*",
        ["vscode"] = ".vscode/*\n!.vscode/settings.json\n!.vscode/extensions.json",
        ["jetbrains"] = ".idea/\n*.iml\nout/",
        ["visualstudio"] = ".vs/\n*.user\n*.suo\n[Dd]ebug/\n[Rr]elease/\nx64/\nx86/",
        ["secrets"] = ".env\n.env.*\n!.env.example\n*.pem\n*.key\n*.pfx\nsecrets.json",
    };
}

/// <summary>Five-field cron (minute hour day month weekday), with lists, ranges, steps and names.</summary>
public sealed class Cron
{
    private readonly bool[] _minute = new bool[60], _hour = new bool[24], _day = new bool[32], _month = new bool[13], _weekday = new bool[7];
    private bool _dayStar, _weekdayStar;
    private string[] _fields = [];

    private static readonly string[] MonthNames = ["", "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];
    private static readonly string[] DayNames = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

    public static Cron Parse(string text)
    {
        var t = text.Trim().ToLowerInvariant() switch
        {
            "@yearly" or "@annually" => "0 0 1 1 *", "@monthly" => "0 0 1 * *", "@weekly" => "0 0 * * 0",
            "@daily" or "@midnight" => "0 0 * * *", "@hourly" => "0 * * * *", var x => x,
        };
        var f = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (f.Length != 5) throw new ToolException("A cron expression has 5 parts: minute hour day month weekday (e.g. 0 9 * * 1-5).");
        var c = new Cron { _fields = f };
        Fill(c._minute, f[0], 0, 59, null, "minute");
        Fill(c._hour, f[1], 0, 23, null, "hour");
        Fill(c._day, f[2], 1, 31, null, "day");
        Fill(c._month, f[3], 1, 12, MonthNames, "month");
        var wd = new bool[8];
        Fill(wd, f[4], 0, 7, [.. DayNames, "sun"], "weekday");
        for (var i = 0; i < 7; i++) c._weekday[i] = wd[i] || (i == 0 && wd[7]);
        c._dayStar = f[2] is "*" or "?";
        c._weekdayStar = f[4] is "*" or "?";
        return c;
    }

    private static void Fill(bool[] set, string field, int min, int max, string[]? names, string what)
    {
        foreach (var part in field.Split(','))
        {
            var (range, step) = part.Contains('/') ? (part[..part.IndexOf('/')], Int(part[(part.IndexOf('/') + 1)..])) : (part, 1);
            if (step < 1) throw new ToolException($"The step in \"{part}\" must be 1 or more.");
            int lo, hi;
            if (range is "*" or "?") (lo, hi) = (min, max);
            else if (range.Contains('-')) { var p = range.Split('-'); (lo, hi) = (Value(p[0]), Value(p[1])); }
            else { lo = Value(range); hi = part.Contains('/') ? max : lo; }
            if (lo < min || hi > max || lo > hi) throw new ToolException($"\"{part}\" is outside {min}-{max} for the {what}.");
            for (var v = lo; v <= hi; v += step) set[v] = true;
        }

        int Value(string s)
        {
            if (names is not null && Array.IndexOf(names, s) is var i and >= 0 && s.Length > 0) return i;
            return Int(s);
        }

        int Int(string s) => int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : throw new ToolException($"\"{s}\" is not valid in the {what} field.");
    }

    private bool DayMatches(DateTime d) =>
        _dayStar && _weekdayStar ? true
        : _dayStar ? _weekday[(int)d.DayOfWeek]
        : _weekdayStar ? _day[d.Day]
        : _day[d.Day] || _weekday[(int)d.DayOfWeek]; // classic cron: either matches when both are set

    public List<DateTime> Next(DateTime from, int count)
    {
        var list = new List<DateTime>();
        var t = new DateTime(from.Year, from.Month, from.Day, from.Hour, from.Minute, 0).AddMinutes(1);
        var limit = t.AddYears(5);
        while (list.Count < count && t < limit)
        {
            if (!_month[t.Month]) { t = new DateTime(t.Year, t.Month, 1).AddMonths(1); continue; }
            if (!DayMatches(t)) { t = t.Date.AddDays(1); continue; }
            if (!_hour[t.Hour]) { t = t.Date.AddHours(t.Hour + 1); continue; }
            if (_minute[t.Minute]) list.Add(t);
            t = t.AddMinutes(1);
        }
        return list;
    }

    public string Describe()
    {
        string List(bool[] set, int min, int max, Func<int, string> name)
        {
            var on = Enumerable.Range(min, max - min + 1).Where(i => set[i]).ToList();
            if (on.Count == max - min + 1) return "every";
            return string.Join(", ", on.Select(name));
        }
        var minutes = _fields[0] == "*" ? "every minute" : _fields[0].StartsWith("*/", StringComparison.Ordinal) ? $"every {_fields[0][2..]} minutes" : $"at minute {List(_minute, 0, 59, i => i.ToString(CultureInfo.InvariantCulture))}";
        var hours = _fields[1] == "*" ? "of every hour" : $"past hour {List(_hour, 0, 23, i => i.ToString(CultureInfo.InvariantCulture))}";
        if (_fields[0].All(char.IsDigit) && _fields[1].All(char.IsDigit))
        {
            minutes = $"at {int.Parse(_fields[1], CultureInfo.InvariantCulture):D2}:{int.Parse(_fields[0], CultureInfo.InvariantCulture):D2}";
            hours = "";
        }
        var days = _dayStar ? "" : $" on day {List(_day, 1, 31, i => i.ToString(CultureInfo.InvariantCulture))} of the month";
        var weekdays = _weekdayStar ? "" : $"{(_dayStar ? " on" : " or on")} {List(_weekday, 0, 6, i => CultureInfo.InvariantCulture.DateTimeFormat.DayNames[i])}";
        var months = _fields[3] == "*" ? "" : $" in {List(_month, 1, 12, i => CultureInfo.InvariantCulture.DateTimeFormat.MonthNames[i - 1])}";
        var s = $"{minutes} {hours}{days}{weekdays}{months}".Replace("  ", " ").Trim();
        return char.ToUpperInvariant(s[0]) + s[1..] + ".";
    }
}

public sealed record SemVer(int Major, int Minor, int Patch, string Pre, string Build) : IComparable<SemVer>
{
    public static SemVer Parse(string text)
    {
        var m = Regex.Match(text.Trim(), @"^[vV=]?(\d+)(?:\.(\d+))?(?:\.(\d+))?(?:-([0-9A-Za-z.-]+))?(?:\+([0-9A-Za-z.-]+))?$");
        if (!m.Success) throw new ToolException($"\"{text.Trim()}\" is not a version like 1.2.3.");
        int N(Group g) => g.Success ? int.Parse(g.Value, CultureInfo.InvariantCulture) : 0;
        return new SemVer(N(m.Groups[1]), N(m.Groups[2]), N(m.Groups[3]), m.Groups[4].Value, m.Groups[5].Value);
    }

    public SemVer Bump(string part) => part switch
    {
        "major" => new(Major + 1, 0, 0, "", ""),
        "minor" => new(Major, Minor + 1, 0, "", ""),
        "patch" => Pre.Length > 0 ? this with { Pre = "", Build = "" } : new(Major, Minor, Patch + 1, "", ""),
        _ => Pre.Length == 0 ? new(Major, Minor, Patch + 1, "0", "")
            : Regex.Match(Pre, @"^(.*?)(\d+)$") is { Success: true } m ? this with { Pre = m.Groups[1].Value + (int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture), Build = "" }
            : this with { Pre = Pre + ".0", Build = "" },
    };

    public int CompareTo(SemVer? o)
    {
        if (o is null) return 1;
        var c = (Major, Minor, Patch).CompareTo((o.Major, o.Minor, o.Patch));
        if (c != 0) return c;
        if (Pre.Length == 0 || o.Pre.Length == 0) return Pre.Length == 0 ? (o.Pre.Length == 0 ? 0 : 1) : -1;
        var a = Pre.Split('.');
        var b = o.Pre.Split('.');
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            var an = int.TryParse(a[i], NumberStyles.None, CultureInfo.InvariantCulture, out var ai);
            var bn = int.TryParse(b[i], NumberStyles.None, CultureInfo.InvariantCulture, out var bi);
            var r = an && bn ? ai.CompareTo(bi) : an ? -1 : bn ? 1 : string.CompareOrdinal(a[i], b[i]);
            if (r != 0) return Math.Sign(r);
        }
        return a.Length.CompareTo(b.Length);
    }

    public override string ToString() => $"{Major}.{Minor}.{Patch}{(Pre.Length > 0 ? "-" + Pre : "")}{(Build.Length > 0 ? "+" + Build : "")}";

    /// <summary>npm-style ranges: ^1.2.3, ~1.2, 1.x, >=1.0.0 &lt;2.0.0, a || b.</summary>
    public static bool Satisfies(SemVer v, string range) =>
        range.Split("||").Any(alt => alt.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).All(c => One(v, c)));

    private static bool One(SemVer v, string c)
    {
        if (c is "*" or "x" or "X") return true;
        string op = Regex.Match(c, @"^(\^|~|>=|<=|>|<|=)?").Value, rest = c[op.Length..];
        var wild = rest.Split('.');
        if (op.Length == 0 && wild.Any(p => p is "x" or "X" or "*") || op.Length == 0 && wild.Length < 3)
        {
            var parts = wild.TakeWhile(p => p is not ("x" or "X" or "*")).Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            return (parts.Length < 1 || v.Major == parts[0]) && (parts.Length < 2 || v.Minor == parts[1]) && (parts.Length < 3 || v.Patch == parts[2]);
        }
        var b = Parse(rest);
        return op switch
        {
            "^" => v.CompareTo(b) >= 0 && (b.Major > 0 ? v.Major == b.Major : b.Minor > 0 ? v.Major == 0 && v.Minor == b.Minor : v.Major == 0 && v.Minor == 0 && v.Patch == b.Patch),
            "~" => v.CompareTo(b) >= 0 && v.Major == b.Major && (wild.Length < 2 || v.Minor == b.Minor),
            ">=" => v.CompareTo(b) >= 0, "<=" => v.CompareTo(b) <= 0, ">" => v.CompareTo(b) > 0, "<" => v.CompareTo(b) < 0,
            _ => v.CompareTo(b) == 0,
        };
    }
}

/// <summary>An HTTP request, read from a curl command or built from fields, written out as code.</summary>
public sealed record Http(string Method, string Url, List<(string Name, string Value)> Headers, string? Body)
{
    /// <summary>Splits like a POSIX shell (quotes, backslash escapes, line continuations), which is how curl commands are copied from browsers.</summary>
    public static List<string> Tokens(string command)
    {
        var tokens = new List<string>();
        var sb = new StringBuilder();
        var any = false;
        char quote = '\0';
        var s = command.Replace("\\\r\n", " ").Replace("\\\n", " ").Replace("^\r\n", " ").Replace("^\n", " ");
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (quote == '\'') { if (c == '\'') quote = '\0'; else sb.Append(c); continue; }
            if (quote == '"')
            {
                if (c == '"') quote = '\0';
                else if (c == '\\' && i + 1 < s.Length && s[i + 1] is '"' or '\\' or '$' or '`') sb.Append(s[++i]);
                else sb.Append(c);
                continue;
            }
            if (c is '\'' or '"') { quote = c; any = true; continue; }
            if (c == '$' && i + 1 < s.Length && s[i + 1] == '\'') { quote = '\''; any = true; i++; continue; }
            if (c == '\\' && i + 1 < s.Length) { sb.Append(s[++i]); any = true; continue; }
            if (char.IsWhiteSpace(c)) { if (sb.Length > 0 || any) tokens.Add(sb.ToString()); sb.Clear(); any = false; continue; }
            sb.Append(c);
        }
        if (quote != '\0') throw new ToolException("A quote in the command is not closed.");
        if (sb.Length > 0 || any) tokens.Add(sb.ToString());
        return tokens;
    }

    public static Http Parse(string command)
    {
        var t = Tokens(command.Trim());
        if (t.Count == 0 || !t[0].EndsWith("curl", StringComparison.OrdinalIgnoreCase) && !t[0].EndsWith("curl.exe", StringComparison.OrdinalIgnoreCase))
            throw new ToolException("Paste a command that starts with curl.");
        string? method = null, url = null, body = null;
        var headers = new List<(string, string)>();
        for (var i = 1; i < t.Count; i++)
        {
            string Next() => i + 1 < t.Count ? t[++i] : throw new ToolException($"{t[i]} needs a value.");
            switch (t[i])
            {
                case "-X" or "--request": method = Next().ToUpperInvariant(); break;
                case "-H" or "--header":
                    var h = Next();
                    var colon = h.IndexOf(':');
                    if (colon > 0) headers.Add((h[..colon].Trim(), h[(colon + 1)..].Trim()));
                    break;
                case "-d" or "--data" or "--data-raw" or "--data-binary" or "--data-ascii" or "--json":
                    var d = Next();
                    if (t[i - 1] == "--json") { headers.Add(("Content-Type", "application/json")); headers.Add(("Accept", "application/json")); }
                    body = body is null ? d : body + "&" + d;
                    break;
                case "--data-urlencode": var u = Next(); body = (body is null ? "" : body + "&") + (u.Contains('=') ? u[..(u.IndexOf('=') + 1)] + Uri.EscapeDataString(u[(u.IndexOf('=') + 1)..]) : Uri.EscapeDataString(u)); break;
                case "-u" or "--user": headers.Add(("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(Next())))); break;
                case "-A" or "--user-agent": headers.Add(("User-Agent", Next())); break;
                case "-b" or "--cookie": headers.Add(("Cookie", Next())); break;
                case "-e" or "--referer": headers.Add(("Referer", Next())); break;
                case "-I" or "--head": method = "HEAD"; break;
                case "--url": url = Next(); break;
                case "-o" or "--output" or "-m" or "--max-time" or "--connect-timeout" or "-w" or "--write-out" or "--retry" or "-x" or "--proxy": Next(); break;
                default:
                    if (!t[i].StartsWith('-')) url ??= t[i];
                    break;
            }
        }
        if (url is null) throw new ToolException("The command has no address.");
        if (body is not null && !headers.Any(h => h.Item1.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)))
            headers.Add(("Content-Type", "application/x-www-form-urlencoded"));
        return new Http(method ?? (body is null ? "GET" : "POST"), url, headers, body);
    }

    private static string Js(string s) => JsonSerializer.Serialize(s, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    private static string Sh(string s) => "'" + s.Replace("'", "'\\''") + "'";
    private static string Ps(string s) => "'" + s.Replace("'", "''") + "'";

    private bool JsonBody => Body is not null && Headers.Any(h => h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase) && h.Value.Contains("json", StringComparison.OrdinalIgnoreCase));

    public string To(string target)
    {
        var sb = new StringBuilder();
        switch (target)
        {
            case "curl":
                sb.Append("curl");
                if (Method != "GET") sb.Append(" -X ").Append(Method);
                sb.Append(' ').Append(Sh(Url));
                foreach (var (n, v) in Headers) sb.Append(" \\\n  -H ").Append(Sh($"{n}: {v}"));
                if (Body is not null) sb.Append(" \\\n  --data-raw ").Append(Sh(Body));
                break;
            case "fetch":
                sb.Append("const response = await fetch(").Append(Js(Url)).Append(", {\n  method: ").Append(Js(Method)).Append(",\n");
                if (Headers.Count > 0)
                {
                    sb.Append("  headers: {\n");
                    foreach (var (n, v) in Headers) sb.Append("    ").Append(Js(n)).Append(": ").Append(Js(v)).Append(",\n");
                    sb.Append("  },\n");
                }
                if (Body is not null) sb.Append("  body: ").Append(JsonBody ? $"JSON.stringify({Body})" : Js(Body)).Append(",\n");
                sb.Append("});\nconst data = await response.").Append(JsonBody || Headers.Any(h => h.Value.Contains("json", StringComparison.OrdinalIgnoreCase)) ? "json" : "text").Append("();");
                break;
            case "axios":
                sb.Append("import axios from \"axios\";\n\nconst response = await axios({\n  method: ").Append(Js(Method.ToLowerInvariant())).Append(",\n  url: ").Append(Js(Url)).Append(",\n");
                if (Headers.Count > 0)
                {
                    sb.Append("  headers: {\n");
                    foreach (var (n, v) in Headers) sb.Append("    ").Append(Js(n)).Append(": ").Append(Js(v)).Append(",\n");
                    sb.Append("  },\n");
                }
                if (Body is not null) sb.Append("  data: ").Append(JsonBody ? Body : Js(Body)).Append(",\n");
                sb.Append("});\nconsole.log(response.data);");
                break;
            case "python":
                sb.Append("import requests\n\n");
                if (Headers.Count > 0) sb.Append("headers = {\n").Append(string.Concat(Headers.Select(h => $"    {Js(h.Name)}: {Js(h.Value)},\n"))).Append("}\n");
                if (Body is not null) sb.Append(JsonBody ? "json_data = " + Body + "\n" : "data = " + Js(Body) + "\n");
                sb.Append("\nresponse = requests.").Append(Method.ToLowerInvariant() is "get" or "post" or "put" or "patch" or "delete" or "head" or "options" ? Method.ToLowerInvariant() + "(" : $"request({Js(Method)}, ")
                  .Append(Js(Url)).Append(Headers.Count > 0 ? ", headers=headers" : "").Append(Body is null ? "" : JsonBody ? ", json=json_data" : ", data=data").Append(")\nprint(response.status_code, response.text)");
                break;
            case "httpie":
                sb.Append("http ").Append(Method).Append(' ').Append(Sh(Url));
                foreach (var (n, v) in Headers) sb.Append(' ').Append(Sh($"{n}:{v}"));
                if (Body is not null) sb.Insert(0, $"echo {Sh(Body)} | ");
                break;
            case "csharp":
                sb.Append("using var client = new HttpClient();\nusing var request = new HttpRequestMessage(new HttpMethod(").Append(Js(Method)).Append("), ").Append(Js(Url)).Append(");\n");
                foreach (var (n, v) in Headers.Where(h => !h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)))
                    sb.Append("request.Headers.TryAddWithoutValidation(").Append(Js(n)).Append(", ").Append(Js(v)).Append(");\n");
                if (Body is not null)
                {
                    var type = Headers.FirstOrDefault(h => h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)).Value ?? "text/plain";
                    sb.Append("request.Content = new StringContent(").Append(Js(Body)).Append(", System.Text.Encoding.UTF8, ").Append(Js(type.Split(';')[0].Trim())).Append(");\n");
                }
                sb.Append("using var response = await client.SendAsync(request);\nvar body = await response.Content.ReadAsStringAsync();");
                break;
            case "powershell":
                sb.Append("$headers = @{\n").Append(string.Concat(Headers.Where(h => !h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)).Select(h => $"    {Ps(h.Name)} = {Ps(h.Value)}\n"))).Append("}\n");
                sb.Append("Invoke-RestMethod -Uri ").Append(Ps(Url)).Append(" -Method ").Append(Method).Append(" -Headers $headers");
                if (Headers.FirstOrDefault(h => h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)).Value is { } ct) sb.Append(" -ContentType ").Append(Ps(ct));
                if (Body is not null) sb.Append(" -Body ").Append(Ps(Body));
                break;
            default: throw new ToolException($"Unknown target {target}.");
        }
        return sb.ToString();
    }
}

/// <summary>Made-up test data. Random every time; nothing real.</summary>
public static class Mock
{
    public static readonly string[] FirstNames =
    [
        "Ada", "Ali", "Amara", "Ana", "Arjun", "Ayesha", "Ben", "Carlos", "Chen", "Chloe", "Daniel", "Diego", "Elena", "Emma", "Fatima", "Felix", "Grace", "Hana",
        "Hassan", "Ibrahim", "Isla", "James", "Jin", "Kai", "Layla", "Leo", "Lucas", "Maya", "Mei", "Mohammed", "Nadia", "Noah", "Olivia", "Omar", "Priya",
        "Rafael", "Sara", "Sofia", "Tariq", "Yuki", "Zainab", "Zoe",
    ];
    public static readonly string[] LastNames =
    [
        "Ahmed", "Ali", "Brown", "Chen", "Costa", "Davis", "Garcia", "Hassan", "Ito", "Jones", "Khan", "Kim", "Lee", "Lopez", "Martin", "Mensah", "Miller",
        "Nguyen", "Novak", "Okafor", "Patel", "Perez", "Rossi", "Santos", "Schmidt", "Silva", "Singh", "Smith", "Tanaka", "Taylor", "Wang", "Wilson", "Yilmaz",
    ];
    private static readonly string[] Cities =
    [
        "Lahore", "Karachi", "London", "Manchester", "New York", "Austin", "Toronto", "Berlin", "Paris", "Madrid", "Dubai", "Istanbul", "Tokyo", "Seoul",
        "Sydney", "Lagos", "Nairobi", "Cairo", "Mumbai", "Singapore", "São Paulo", "Mexico City",
    ];
    private static readonly string[] Countries = ["Pakistan", "United Kingdom", "United States", "Canada", "Germany", "France", "Spain", "UAE", "Turkey", "Japan", "Australia", "Nigeria", "India", "Brazil"];
    private static readonly string[] Streets = ["High Street", "Station Road", "Park Avenue", "Main Street", "Church Lane", "Mall Road", "Garden Way", "Lake View", "Oak Drive", "Canal Road"];
    private static readonly string[] CompanyWords = ["Blue", "North", "Bright", "Swift", "Green", "Cedar", "Silver", "Prime", "Atlas", "Nova", "Summit", "River"];
    private static readonly string[] CompanyKinds = ["Labs", "Systems", "Studio", "Works", "Logistics", "Foods", "Health", "Media", "Partners", "Digital"];
    private static readonly string[] Jobs = ["Engineer", "Designer", "Accountant", "Teacher", "Nurse", "Analyst", "Manager", "Writer", "Developer", "Consultant", "Sales lead", "Chef"];
    private static readonly string[] Domains = ["example.com", "example.org", "example.net", "mail.test", "inbox.test"];

    public static readonly string[] Fields = ["id", "uuid", "name", "first_name", "last_name", "email", "phone", "city", "country", "address", "company", "job", "age", "date", "price", "boolean", "color", "ip", "url"];

    public static string Pick(string[] list) => list[RandomNumberGenerator.GetInt32(list.Length)];
    private static int R(int min, int max) => RandomNumberGenerator.GetInt32(min, max + 1);

    public static List<List<(string Field, object Value)>> Rows(string fieldsText, int count)
    {
        var fields = fieldsText.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Select(f => f.ToLowerInvariant()).ToList();
        var unknown = fields.Where(f => !Fields.Contains(f)).ToList();
        if (fields.Count == 0 || unknown.Count > 0) throw new ToolException($"Unknown field{(unknown.Count == 1 ? "" : "s")}: {string.Join(", ", unknown)}. Use: {string.Join(", ", Fields)}.");
        var rows = new List<List<(string, object)>>();
        for (var i = 1; i <= count; i++)
        {
            string first = Pick(FirstNames), last = Pick(LastNames);
            rows.Add(fields.Select(f => (f, f switch
            {
                "id" => (object)i,
                "uuid" => Guid.NewGuid().ToString(),
                "name" => $"{first} {last}",
                "first_name" => first,
                "last_name" => last,
                "email" => $"{first.ToLowerInvariant()}.{last.ToLowerInvariant()}{R(1, 99)}@{Pick(Domains)}",
                "phone" => $"+1 555 {R(100, 999)} {R(1000, 9999)}",
                "city" => Pick(Cities),
                "country" => Pick(Countries),
                "address" => $"{R(1, 250)} {Pick(Streets)}",
                "company" => $"{Pick(CompanyWords)} {Pick(CompanyKinds)}",
                "job" => Pick(Jobs),
                "age" => R(18, 80),
                "date" => new DateTime(2020, 1, 1).AddDays(R(0, 2500)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                "price" => Math.Round(R(100, 99999) / 100.0, 2),
                "boolean" => R(0, 1) == 1,
                "color" => $"#{R(0, 0xFFFFFF):X6}",
                "ip" => $"10.{R(0, 255)}.{R(0, 255)}.{R(1, 254)}",
                _ => $"https://{Pick(Domains)}/{TextTools.Slug(Pick(CompanyWords) + " " + Pick(Jobs))}",
            })).ToList());
        }
        return rows;
    }

    public static string Json(List<List<(string Field, object Value)>> rows) =>
        JsonSerializer.Serialize(rows.Select(r => r.ToDictionary(c => c.Field, c => c.Value)),
            new JsonSerializerOptions { WriteIndented = true, NewLine = "\n", Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public static string Csv(List<List<(string Field, object Value)>> rows)
    {
        static string Cell(object v)
        {
            var s = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            if (v is bool b) s = b ? "true" : "false";
            return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
        var sb = new StringBuilder(string.Join(",", rows[0].Select(c => c.Field))).Append('\n');
        foreach (var r in rows) sb.Append(string.Join(",", r.Select(c => Cell(c.Value)))).Append('\n');
        return sb.ToString();
    }

    public static string Sql(List<List<(string Field, object Value)>> rows, string table)
    {
        var name = Regex.IsMatch(table, "^[A-Za-z_][A-Za-z0-9_]*$") ? table : throw new ToolException("Use letters, digits and _ for the table name.");
        var sb = new StringBuilder();
        foreach (var r in rows)
            sb.Append(CultureInfo.InvariantCulture, $"INSERT INTO {name} ({string.Join(", ", r.Select(c => c.Field))}) VALUES (")
              .Append(string.Join(", ", r.Select(c => c.Value switch
              {
                  bool b => b ? "TRUE" : "FALSE",
                  int or double => Convert.ToString(c.Value, CultureInfo.InvariantCulture),
                  _ => "'" + Convert.ToString(c.Value, CultureInfo.InvariantCulture)!.Replace("'", "''") + "'",
              }))).Append(");\n");
        return sb.ToString();
    }
}
