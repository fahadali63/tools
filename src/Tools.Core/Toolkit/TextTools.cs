using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Tools.Core.Toolkit;

/// <summary>Text tools: case, counting, lines, find and replace, extraction, cleanup, fancy letters.</summary>
public static partial class TextTools
{
    public const string Category = "Text";
    internal static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(2);

    public static IEnumerable<ITool> All()
    {
        // Case
        yield return Case("uppercase", "UPPERCASE", s => s.ToUpperInvariant());
        yield return Case("lowercase", "lowercase", s => s.ToLowerInvariant());
        yield return Case("title-case", "Title Case", TitleCase);
        yield return Case("sentence-case", "Sentence case", SentenceCase);
        yield return Case("camel-case", "camelCase", s => JoinWords(s, "", first: Lower, rest: Capital));
        yield return Case("pascal-case", "PascalCase", s => JoinWords(s, "", first: Capital, rest: Capital));
        yield return Case("snake-case", "snake_case", s => JoinWords(s, "_", Lower, Lower));
        yield return Case("constant-case", "CONSTANT_CASE", s => JoinWords(s, "_", Upper, Upper));
        yield return Case("kebab-case", "kebab-case", s => JoinWords(s, "-", Lower, Lower));
        yield return Case("dot-case", "dot.case", s => JoinWords(s, ".", Lower, Lower));
        yield return Case("path-case", "path/case", s => JoinWords(s, "/", Lower, Lower));
        yield return new TextTool("case-converter", "Case converter", Category,
            (s, a) => ConvertCase(s, a.Choice("to")),
            new ToolParam("to", "Convert to", ParamType.Choice, "lower",
                ["upper", "lower", "title", "sentence", "camel", "pascal", "snake", "constant", "kebab", "dot", "path", "alternating", "inverse"]));

        // Counting
        yield return new TextTool("word-counter", "Word counter", Category, (s, _) => Stats(s).Report());
        yield return new TextTool("character-counter", "Character counter", Category, (s, _) => Stats(s).Report());
        yield return new TextTool("line-counter", "Line counter", Category, (s, _) => Stats(s).Lines.ToString(CultureInfo.InvariantCulture));
        yield return new TextTool("sentence-counter", "Sentence counter", Category, (s, _) => Stats(s).Sentences.ToString(CultureInfo.InvariantCulture));
        yield return new TextTool("paragraph-counter", "Paragraph counter", Category, (s, _) => Stats(s).Paragraphs.ToString(CultureInfo.InvariantCulture));
        yield return new TextTool("text-analyzer", "Text analyzer", Category, (s, _) => Stats(s).Report(withTopWords: true, s));
        yield return new TextTool("reading-time", "Reading time", Category,
            (s, a) => ReadingTime(Stats(s).Words, a.Number("wpm")),
            new ToolParam("wpm", "Words per minute", ParamType.Number, "230", Min: 50, Max: 1000));
        yield return new TextTool("social-character-counter", "Social character counter", Category, (s, _) => SocialCount(s));
        yield return new TextTool("duplicate-word-finder", "Duplicate word finder", Category, (s, _) => DuplicateWords(s));
        yield return new TextTool("repeated-phrase-finder", "Repeated phrase finder", Category,
            (s, a) => RepeatedPhrases(s, a.Int("words")),
            new ToolParam("words", "Words per phrase", ParamType.Number, "3", Min: 2, Max: 10));

        // Lines
        yield return new TextTool("sort-lines", "Sort lines", Category,
            (s, a) => SortLines(s, a.Choice("order"), a.Bool("ignoreCase")),
            new ToolParam("order", "Order", ParamType.Choice, "a-z", ["a-z", "z-a", "length", "length-desc", "natural"]),
            new ToolParam("ignoreCase", "Ignore case", ParamType.Bool, "true"));
        yield return new TextTool("reverse-lines", "Reverse lines", Category, (s, _) => JoinLines(SplitLines(s).Reverse()));
        yield return new TextTool("shuffle-lines", "Shuffle lines", Category, (s, _) => JoinLines(Shuffle(SplitLines(s))));
        yield return new TextTool("remove-duplicate-lines", "Remove duplicate lines", Category,
            (s, a) => JoinLines(SplitLines(s).DistinctBy(l => a.Bool("ignoreCase") ? l.ToLowerInvariant() : l)),
            new ToolParam("ignoreCase", "Ignore case", ParamType.Bool, "false"));
        yield return new TextTool("remove-empty-lines", "Remove empty lines", Category, (s, _) => JoinLines(SplitLines(s).Where(l => l.Trim().Length > 0)));
        yield return new TextTool("trim-whitespace", "Trim whitespace", Category, (s, _) => JoinLines(SplitLines(s).Select(l => l.Trim())));
        yield return new TextTool("remove-extra-spaces", "Remove extra spaces", Category, (s, _) => JoinLines(SplitLines(s).Select(l => Spaces().Replace(l.Trim(), " "))));
        yield return new TextTool("line-numbers", "Add line numbers", Category,
            (s, a) => LineNumbers(s, a.Int("start"), a.Text("separator")),
            new ToolParam("start", "Start at", ParamType.Number, "1"),
            new ToolParam("separator", "Separator", ParamType.Text, ". "));
        yield return new TextTool("line-break-formatter", "Line break formatter", Category,
            (s, a) => LineBreaks(s, a.Choice("mode")),
            new ToolParam("mode", "Mode", ParamType.Choice, "join", ["join", "paragraphs", "to-crlf", "to-lf"]));
        yield return new TextTool("whitespace-visualizer", "Whitespace visualizer", Category,
            (s, _) => s.Replace(" ", "·").Replace("\t", "→\t").Replace("\r", "␍").Replace("\n", "␊\n"));

        // Find, replace, extract, clean
        yield return new TextTool("find-replace", "Find and replace", Category,
            (s, a) => FindReplace(s, a.Text("find"), a.Text("replace"), a.Bool("regex"), a.Bool("ignoreCase")),
            new ToolParam("find", "Find"), new ToolParam("replace", "Replace with"),
            new ToolParam("regex", "Regular expression", ParamType.Bool, "false"),
            new ToolParam("ignoreCase", "Ignore case", ParamType.Bool, "false"));
        yield return Extract("extract-emails", "Extract emails", EmailRegex());
        yield return Extract("extract-urls", "Extract URLs", UrlRegex());
        yield return Extract("extract-numbers", "Extract numbers", NumberRegex());
        yield return Extract("extract-hashtags", "Extract hashtags", HashtagRegex());
        yield return Extract("extract-mentions", "Extract mentions", MentionRegex());
        yield return Extract("extract-phone-numbers", "Extract phone numbers", PhoneRegex());
        yield return new TextTool("markdown-link-extractor", "Markdown link extractor", Category,
            (s, _) => JoinLines(MarkdownLink().Matches(s).Select(m => $"{m.Groups[1].Value}\t{m.Groups[2].Value}").Distinct()));
        yield return new TextTool("strip-html-tags", "Strip HTML tags", Category, (s, _) => StripHtml(s));
        yield return new TextTool("text-cleaner", "Text cleaner", Category, (s, a) => Clean(s, a),
            new ToolParam("trim", "Trim lines", ParamType.Bool, "true"),
            new ToolParam("spaces", "Collapse spaces", ParamType.Bool, "true"),
            new ToolParam("empty", "Remove empty lines", ParamType.Bool, "false"),
            new ToolParam("quotes", "Straighten quotes", ParamType.Bool, "true"),
            new ToolParam("invisible", "Remove invisible characters", ParamType.Bool, "true"));
        yield return new TextTool("text-redactor", "Text redactor", Category,
            (s, a) => Redact(s, a.Text("words"), a.Bool("emails"), a.Bool("phones"), a.Bool("numbers")),
            new ToolParam("words", "Words to hide (comma separated)"),
            new ToolParam("emails", "Hide emails", ParamType.Bool, "true"),
            new ToolParam("phones", "Hide phone numbers", ParamType.Bool, "true"),
            new ToolParam("numbers", "Hide other numbers", ParamType.Bool, "false"));
        yield return new TextTool("slug-generator", "Slug generator", Category, (s, a) => Slug(s, a.Text("separator", "-")),
            new ToolParam("separator", "Separator", ParamType.Text, "-"));
        yield return new TextTool("smart-quotes", "Smart quotes", Category,
            (s, a) => a.Choice("mode") == "curly" ? SmartQuotes(s) : StraightQuotes(s),
            new ToolParam("mode", "Mode", ParamType.Choice, "curly", ["curly", "straight"]));
        yield return new TextTool("hashtag-formatter", "Hashtag formatter", Category,
            (s, _) => string.Join(' ', s.Split([',', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(t => "#" + JoinWords(t, "", Capital, Capital)).Where(t => t.Length > 1).Distinct()));
        yield return new TextTool("thread-splitter", "Thread splitter", Category,
            (s, a) => ThreadSplit(s, a.Int("limit"), a.Bool("number")),
            new ToolParam("limit", "Characters per post", ParamType.Number, "280", Min: 40, Max: 10000),
            new ToolParam("number", "Add 1/n numbering", ParamType.Bool, "true"));
        yield return new TextTool("caption-formatter", "Caption formatter", Category,
            (s, _) => JoinLines(SplitLines(s).Select(l => l.Trim().Length == 0 ? "⠀" : l.TrimEnd())));

        // Fancy letters
        yield return new TextTool("bold-text-generator", "Bold text", Category, (s, _) => Fancy.Map(s, Fancy.Style.Bold));
        yield return new TextTool("italic-text-generator", "Italic text", Category, (s, _) => Fancy.Map(s, Fancy.Style.Italic));
        yield return new TextTool("cursive-text-generator", "Cursive text", Category, (s, _) => Fancy.Map(s, Fancy.Style.Script));
        yield return new TextTool("bubble-text", "Bubble text", Category, (s, _) => Fancy.Map(s, Fancy.Style.Circled));
        yield return new TextTool("small-caps-text", "Small caps", Category, (s, _) => Fancy.SmallCaps(s));
        yield return new TextTool("strikethrough-text", "Strikethrough text", Category,
            (s, _) => string.Concat(s.EnumerateRunes().Select(r => Rune.IsWhiteSpace(r) ? r.ToString() : r + "̶")));
        yield return new TextTool("upside-down-text", "Upside down text", Category, (s, _) => Fancy.UpsideDown(s));
        yield return new TextTool("fancy-text-generator", "Fancy text", Category, (s, _) => Fancy.AllStyles(s));
        yield return new TextTool("fancy-to-plain-text", "Fancy to plain text", Category, (s, _) => Fancy.ToPlain(s));
    }

    // ---------- case ----------

    private static TextTool Case(string id, string name, Func<string, string> convert) =>
        new(id, name, Category, (s, _) => JoinLines(SplitLines(s).Select(convert)));

    private static string Lower(string w) => w.ToLowerInvariant();
    private static string Upper(string w) => w.ToUpperInvariant();
    private static string Capital(string w) => w.Length == 0 ? w : char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant();

    /// <summary>Splits "helloWorld", "Hello_world", "HTTPServer2" into words.</summary>
    public static IReadOnlyList<string> Words(string s) => WordRegex().Matches(s).Select(m => m.Value).ToList();

    public static string JoinWords(string s, string separator, Func<string, string> first, Func<string, string> rest)
    {
        var words = Words(s);
        return string.Join(separator, words.Select((w, i) => i == 0 ? first(w) : rest(w)));
    }

    private static readonly HashSet<string> Minor = ["a", "an", "and", "as", "at", "but", "by", "for", "in", "nor", "of", "on", "or", "so", "the", "to", "up", "yet", "via", "vs"];

    public static string TitleCase(string s)
    {
        var tokens = Regex.Split(s, @"(\s+)");
        var wordIndexes = tokens.Select((t, i) => (t, i)).Where(x => x.t.Trim().Length > 0).Select(x => x.i).ToList();
        for (var n = 0; n < wordIndexes.Count; n++)
        {
            var i = wordIndexes[n];
            var lower = tokens[i].ToLowerInvariant();
            var edge = n == 0 || n == wordIndexes.Count - 1;
            tokens[i] = !edge && Minor.Contains(lower.Trim('.', ',', ':', ';', '!', '?', '"', '\'')) ? lower : CapitalFirstLetter(lower);
        }
        return string.Concat(tokens);
    }

    private static string CapitalFirstLetter(string w)
    {
        for (var i = 0; i < w.Length; i++)
            if (char.IsLetter(w[i])) return w[..i] + char.ToUpperInvariant(w[i]) + w[(i + 1)..];
        return w;
    }

    public static string SentenceCase(string s)
    {
        var sb = new StringBuilder(s.Length);
        var start = true;
        foreach (var c in s.ToLowerInvariant())
        {
            if (start && char.IsLetter(c)) { sb.Append(char.ToUpperInvariant(c)); start = false; }
            else sb.Append(c);
            if (c is '.' or '!' or '?' or '\n') start = true;
        }
        return sb.ToString();
    }

    public static string ConvertCase(string s, string to) => to switch
    {
        "upper" => s.ToUpperInvariant(),
        "lower" => s.ToLowerInvariant(),
        "title" => TitleCase(s),
        "sentence" => SentenceCase(s),
        "camel" => JoinLines(SplitLines(s).Select(l => JoinWords(l, "", Lower, Capital))),
        "pascal" => JoinLines(SplitLines(s).Select(l => JoinWords(l, "", Capital, Capital))),
        "snake" => JoinLines(SplitLines(s).Select(l => JoinWords(l, "_", Lower, Lower))),
        "constant" => JoinLines(SplitLines(s).Select(l => JoinWords(l, "_", Upper, Upper))),
        "kebab" => JoinLines(SplitLines(s).Select(l => JoinWords(l, "-", Lower, Lower))),
        "dot" => JoinLines(SplitLines(s).Select(l => JoinWords(l, ".", Lower, Lower))),
        "path" => JoinLines(SplitLines(s).Select(l => JoinWords(l, "/", Lower, Lower))),
        "alternating" => string.Concat(s.Select((c, i) => i % 2 == 0 ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c))),
        "inverse" => string.Concat(s.Select(c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c))),
        _ => throw new ToolException($"Unknown case \"{to}\"."),
    };

    // ---------- counting ----------

    public sealed record TextStats(int Characters, int CharactersNoSpaces, int Words, int Lines, int Sentences, int Paragraphs, int Bytes)
    {
        public string Report(bool withTopWords = false, string? text = null)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Words: {Words}");
            sb.AppendLine($"Characters: {Characters}");
            sb.AppendLine($"Characters without spaces: {CharactersNoSpaces}");
            sb.AppendLine($"Sentences: {Sentences}");
            sb.AppendLine($"Paragraphs: {Paragraphs}");
            sb.AppendLine($"Lines: {Lines}");
            sb.AppendLine($"Bytes (UTF-8): {Bytes}");
            sb.Append($"Reading time: {ReadingTime(Words, 230)}");
            if (withTopWords && text != null)
            {
                var top = Regex.Matches(text.ToLowerInvariant(), @"\p{L}[\p{L}\p{N}'’-]*")
                    .Select(m => m.Value).Where(w => w.Length > 3)
                    .GroupBy(w => w).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Take(10);
                sb.AppendLine().Append("Top words: ").Append(string.Join(", ", top.Select(g => $"{g.Key} ({g.Count()})")));
            }
            return sb.ToString();
        }
    }

    public static TextStats Stats(string s)
    {
        var characters = new StringInfo(s).LengthInTextElements;
        var noSpaces = new StringInfo(new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray())).LengthInTextElements;
        var words = Regex.Matches(s, @"[\p{L}\p{N}]+(?:['’.-][\p{L}\p{N}]+)*").Count;
        var lines = s.Length == 0 ? 0 : SplitLines(s).Count;
        var sentences = Regex.Matches(s, @"[^.!?\s][^.!?]*(?:[.!?]+|$)").Count(m => Regex.IsMatch(m.Value, @"[\p{L}\p{N}]"));
        var paragraphs = Regex.Split(s.Trim(), @"\r?\n\s*\r?\n").Count(p => p.Trim().Length > 0);
        return new TextStats(characters, noSpaces, words, lines, sentences, paragraphs, Encoding.UTF8.GetByteCount(s));
    }

    public static string ReadingTime(int words, double wpm)
    {
        var seconds = (int)Math.Ceiling(words / wpm * 60);
        return seconds < 60 ? $"{seconds} sec" : $"{seconds / 60} min {seconds % 60} sec";
    }

    private static string SocialCount(string s)
    {
        var n = new StringInfo(s).LengthInTextElements;
        var limits = new (string, int)[] { ("X / Twitter", 280), ("Threads", 500), ("Bluesky", 300), ("Instagram caption", 2200), ("LinkedIn post", 3000), ("Facebook post", 63206), ("YouTube title", 100), ("Meta description", 160) };
        return $"Characters: {n}\n" + string.Join("\n", limits.Select(l => $"{l.Item1}: {(n <= l.Item2 ? $"{l.Item2 - n} left" : $"{n - l.Item2} over")} (limit {l.Item2})"));
    }

    private static string DuplicateWords(string s)
    {
        var groups = Regex.Matches(s.ToLowerInvariant(), @"\p{L}[\p{L}'’-]*").Select(m => m.Value)
            .GroupBy(w => w).Where(g => g.Count() > 1).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
        var doubled = Regex.Matches(s, @"\b(\w+)\s+\1\b", RegexOptions.IgnoreCase, RegexTimeout).Select(m => m.Value).ToList();
        var sb = new StringBuilder();
        if (doubled.Count > 0) sb.AppendLine("Doubled words: " + string.Join(", ", doubled.Distinct()));
        sb.Append(groups.Count == 0 ? "No repeated words." : string.Join("\n", groups.Select(g => $"{g.Key}: {g.Count()}")));
        return sb.ToString();
    }

    private static string RepeatedPhrases(string s, int size)
    {
        var words = Regex.Matches(s.ToLowerInvariant(), @"[\p{L}\p{N}'’]+").Select(m => m.Value).ToList();
        var phrases = Enumerable.Range(0, Math.Max(0, words.Count - size + 1))
            .Select(i => string.Join(' ', words.Skip(i).Take(size)))
            .GroupBy(p => p).Where(g => g.Count() > 1).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).ToList();
        return phrases.Count == 0 ? "No repeated phrases." : string.Join("\n", phrases.Select(g => $"{g.Key}: {g.Count()}"));
    }

    // ---------- lines ----------

    public static IReadOnlyList<string> SplitLines(string s) => s.Length == 0 ? [] : s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
    public static string JoinLines(IEnumerable<string> lines) => string.Join("\n", lines);

    public static string SortLines(string s, string order, bool ignoreCase)
    {
        var comparer = ignoreCase ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var lines = SplitLines(s);
        IEnumerable<string> sorted = order switch
        {
            "z-a" => lines.OrderByDescending(l => l, comparer),
            "length" => lines.OrderBy(l => l.Length).ThenBy(l => l, comparer),
            "length-desc" => lines.OrderByDescending(l => l.Length).ThenBy(l => l, comparer),
            "natural" => lines.OrderBy(l => l, new NaturalComparer(ignoreCase)),
            _ => lines.OrderBy(l => l, comparer),
        };
        return JoinLines(sorted);
    }

    /// <summary>Sorts "file2" before "file10".</summary>
    public sealed class NaturalComparer(bool ignoreCase) : IComparer<string>
    {
        public int Compare(string? x, string? y)
        {
            var a = Regex.Split(x ?? "", @"(\d+)");
            var b = Regex.Split(y ?? "", @"(\d+)");
            for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
            {
                int c;
                if (i % 2 == 1 && System.Numerics.BigInteger.TryParse(a[i], out var na) && System.Numerics.BigInteger.TryParse(b[i], out var nb))
                    c = na.CompareTo(nb);
                else
                    c = string.Compare(a[i], b[i], ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
                if (c != 0) return c;
            }
            return a.Length.CompareTo(b.Length);
        }
    }

    private static List<string> Shuffle(IEnumerable<string> lines)
    {
        var list = lines.ToList();
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    private static string LineNumbers(string s, int start, string separator)
    {
        var lines = SplitLines(s);
        var width = (start + lines.Count - 1).ToString(CultureInfo.InvariantCulture).Length;
        return JoinLines(lines.Select((l, i) => (start + i).ToString(CultureInfo.InvariantCulture).PadLeft(width) + separator + l));
    }

    private static string LineBreaks(string s, string mode) => mode switch
    {
        "join" => Spaces().Replace(string.Join(" ", SplitLines(s).Select(l => l.Trim())), " ").Trim(),
        "paragraphs" => string.Join("\n\n", Regex.Split(s.Replace("\r\n", "\n").Trim(), @"\n\s*\n")
            .Select(p => Spaces().Replace(p.Replace('\n', ' '), " ").Trim()).Where(p => p.Length > 0)),
        "to-crlf" => string.Join("\r\n", SplitLines(s)),
        _ => JoinLines(SplitLines(s)),
    };

    // ---------- find, extract, clean ----------

    public static string FindReplace(string s, string find, string replace, bool regex, bool ignoreCase)
    {
        if (find.Length == 0) throw new ToolException("Type what to find.");
        if (!regex) return s.Replace(find, replace, ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        try
        {
            return Regex.Replace(s, find, replace, ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None, RegexTimeout);
        }
        catch (ArgumentException e) { throw new ToolException("That pattern is not valid: " + e.Message); }
        catch (RegexMatchTimeoutException) { throw new ToolException("That pattern takes too long on this text."); }
    }

    private static TextTool Extract(string id, string name, Regex regex) =>
        new(id, name, Category, (s, a) =>
        {
            var found = regex.Matches(s).Select(m => m.Value.TrimEnd('.', ',', ';', ':', ')', '!', '?'));
            if (a.Bool("unique")) found = found.Distinct(StringComparer.OrdinalIgnoreCase);
            return JoinLines(found);
        }, new ToolParam("unique", "Unique only", ParamType.Bool, "true"));

    public static string StripHtml(string s)
    {
        var noScripts = Regex.Replace(s, @"<(script|style)\b[^>]*>.*?</\1\s*>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline, RegexTimeout);
        var breaks = Regex.Replace(noScripts, @"<\s*(br|/p|/div|/li|/h[1-6]|/tr)\b[^>]*>", "\n", RegexOptions.IgnoreCase, RegexTimeout);
        var text = WebUtility.HtmlDecode(Regex.Replace(breaks, "<[^>]+>", "", RegexOptions.None, RegexTimeout));
        return Regex.Replace(JoinLines(SplitLines(text).Select(l => Spaces().Replace(l, " ").Trim())), @"\n{3,}", "\n\n").Trim();
    }

    private static string Clean(string s, ToolArgs a)
    {
        if (a.Bool("invisible")) s = Regex.Replace(s, "[​-‍⁠﻿­]", "");
        if (a.Bool("quotes")) s = StraightQuotes(s);
        IEnumerable<string> lines = SplitLines(s);
        if (a.Bool("spaces")) lines = lines.Select(l => Spaces().Replace(l, " "));
        if (a.Bool("trim")) lines = lines.Select(l => l.Trim());
        if (a.Bool("empty")) lines = lines.Where(l => l.Trim().Length > 0);
        return JoinLines(lines);
    }

    private static string Redact(string s, string words, bool emails, bool phones, bool numbers)
    {
        static string Block(Match m) => new('█', m.Value.Length);
        if (emails) s = EmailRegex().Replace(s, Block);
        if (phones) s = PhoneRegex().Replace(s, Block);
        if (numbers) s = Regex.Replace(s, @"\d", "█");
        foreach (var w in words.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            s = Regex.Replace(s, Regex.Escape(w), Block, RegexOptions.IgnoreCase, RegexTimeout);
        return s;
    }

    public static string Slug(string s, string separator = "-")
    {
        var plain = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) plain.Append(c);
        var lowered = plain.ToString().Replace("&", " and ").Replace("ß", "ss").Replace("æ", "ae").Replace("ø", "o").ToLowerInvariant();
        return Regex.Replace(Regex.Replace(lowered, @"[^a-z0-9]+", separator), $"^{Regex.Escape(separator)}+|{Regex.Escape(separator)}+$", "");
    }

    public static string SmartQuotes(string s)
    {
        s = Regex.Replace(s, "(^|[\\s(\\[{—-])\"", "$1“");
        s = s.Replace("\"", "”");
        s = Regex.Replace(s, "(^|[\\s(\\[{—-])'", "$1‘");
        s = s.Replace("'", "’");
        return s.Replace("...", "…").Replace("--", "—");
    }

    public static string StraightQuotes(string s) =>
        s.Replace('“', '"').Replace('”', '"').Replace('„', '"').Replace('″', '"')
         .Replace('‘', '\'').Replace('’', '\'').Replace('‚', '\'').Replace('′', '\'')
         .Replace("…", "...");

    private static string ThreadSplit(string s, int limit, bool number)
    {
        var reserve = number ? 8 : 0;
        var words = Regex.Split(s.Trim(), @"\s+").Where(w => w.Length > 0);
        var posts = new List<string>();
        var current = new StringBuilder();
        foreach (var word in words)
        {
            if (current.Length > 0 && current.Length + 1 + word.Length > limit - reserve)
            {
                posts.Add(current.ToString());
                current.Clear();
            }
            if (current.Length > 0) current.Append(' ');
            current.Append(word);
        }
        if (current.Length > 0) posts.Add(current.ToString());
        return string.Join("\n\n", posts.Select((p, i) => number && posts.Count > 1 ? $"{p} {i + 1}/{posts.Count}" : p));
    }

    [GeneratedRegex(@"\p{Lu}+(?=\p{Lu}\p{Ll})|\p{Lu}?\p{Ll}+|\p{Lu}+|\p{Lo}+|\d+")] private static partial Regex WordRegex();
    [GeneratedRegex(@"[ \t]+")] private static partial Regex Spaces();
    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")] internal static partial Regex EmailRegex();
    [GeneratedRegex(@"\b(?:https?://|www\.)[^\s<>""']+", RegexOptions.IgnoreCase)] private static partial Regex UrlRegex();
    [GeneratedRegex(@"-?\d+(?:[.,]\d+)*(?:\.\d+)?")] private static partial Regex NumberRegex();
    [GeneratedRegex(@"(?<![\w&])#[\p{L}\p{N}_]+")] private static partial Regex HashtagRegex();
    [GeneratedRegex(@"(?<![\w.])@[A-Za-z0-9_](?:[A-Za-z0-9_.]*[A-Za-z0-9_])?")] private static partial Regex MentionRegex();
    [GeneratedRegex(@"(?<!\w)\+?\(?\d{1,4}\)?[\s.-]?\(?\d{2,4}\)?[\s.-]?\d{3,4}[\s.-]?\d{3,4}(?!\w)")] internal static partial Regex PhoneRegex();
    [GeneratedRegex(@"\[([^\]]*)\]\(([^)\s]+)(?:\s+""[^""]*"")?\)")] private static partial Regex MarkdownLink();
}

/// <summary>Unicode letter styles for social posts. They are real characters, so they paste anywhere.</summary>
public static class Fancy
{
    public enum Style { Bold, Italic, Script, Circled }

    public static string Map(string s, Style style)
    {
        var sb = new StringBuilder(s.Length * 2);
        foreach (var c in s)
        {
            int? cp = style switch
            {
                Style.Bold => c is >= 'A' and <= 'Z' ? 0x1D400 + (c - 'A') : c is >= 'a' and <= 'z' ? 0x1D41A + (c - 'a') : c is >= '0' and <= '9' ? 0x1D7CE + (c - '0') : (int?)null,
                Style.Italic => c == 'h' ? 0x210E : c is >= 'A' and <= 'Z' ? 0x1D434 + (c - 'A') : c is >= 'a' and <= 'z' ? 0x1D44E + (c - 'a') : (int?)null,
                Style.Script => c is >= 'A' and <= 'Z' ? 0x1D4D0 + (c - 'A') : c is >= 'a' and <= 'z' ? 0x1D4EA + (c - 'a') : (int?)null,
                Style.Circled => c is >= 'A' and <= 'Z' ? 0x24B6 + (c - 'A') : c is >= 'a' and <= 'z' ? 0x24D0 + (c - 'a') : c == '0' ? 0x24EA : c is >= '1' and <= '9' ? 0x2460 + (c - '1') : (int?)null,
                _ => null,
            };
            if (cp is { } v) sb.Append(char.ConvertFromUtf32(v)); else sb.Append(c);
        }
        return sb.ToString();
    }

    private const string Plain = "abcdefghijklmnopqrstuvwxyz";
    private const string Caps = "ᴀʙᴄᴅᴇꜰɢʜɪᴊᴋʟᴍɴᴏᴘǫʀꜱᴛᴜᴠᴡxʏᴢ";

    public static string SmallCaps(string s) =>
        string.Concat(s.Select(c => char.IsAsciiLetterLower(c) ? Caps[c - 'a'] : c));

    private static readonly Dictionary<char, char> Flip = BuildFlip();

    private static Dictionary<char, char> BuildFlip()
    {
        const string from = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,!?'\"()[]{}<>_&";
        const string to = "ɐqɔpǝɟƃɥᴉɾʞlɯuodbɹsʇnʌʍxʎz∀ꓭƆꓷƎℲ⅁HIſꓘ⅂WNOԀΌꓤS⊥∩ΛMX⅄Z0⇂ᘔƐㄣϛ9ㄥ86˙'¡¿,„)(][}{><‾⅋";
        var map = new Dictionary<char, char>();
        for (var i = 0; i < Math.Min(from.Length, to.Length); i++) map[from[i]] = to[i];
        return map;
    }

    public static string UpsideDown(string s)
    {
        var chars = s.Select(c => Flip.GetValueOrDefault(c, c)).ToArray();
        Array.Reverse(chars);
        return TextTools.JoinLines(new string(chars).Split('\n'));
    }

    public static string AllStyles(string s) => string.Join("\n",
        Map(s, Style.Bold), Map(s, Style.Italic), Map(s, Style.Script), Map(s, Style.Circled),
        SmallCaps(s), UpsideDown(s));

    /// <summary>Back to plain letters. NFKC folds the math and circled letters; small caps and flips need the tables.</summary>
    public static string ToPlain(string s)
    {
        var folded = s.Replace("̶", "").Normalize(NormalizationForm.FormKC);
        var sb = new StringBuilder(folded.Length);
        foreach (var c in folded)
        {
            var i = Caps.IndexOf(c);
            sb.Append(i >= 0 ? Plain[i] : c);
        }
        return sb.ToString();
    }
}
