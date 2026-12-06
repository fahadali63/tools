using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Tools.Core.Toolkit;

namespace Tools.Engines.Toolkit;

/// <summary>A forgiving HTML reader: enough of a tree to format, minify and turn into Markdown.</summary>
public sealed class HtmlNode
{
    public string? Name { get; init; }              // null for text, "#comment", "!doctype"
    public List<(string Name, string? Value)> Attrs { get; } = [];
    public List<HtmlNode> Children { get; } = [];
    public string Text { get; set; } = "";           // text, comment body, or the raw body of script/style/pre/textarea
    public HtmlNode? Parent { get; set; }

    public bool IsText => Name is null;
    public string? Attr(string name) => Attrs.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    public static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase)
        { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr" };

    public static readonly HashSet<string> Raw = new(StringComparer.OrdinalIgnoreCase) { "script", "style", "textarea", "pre" };

    public static readonly HashSet<string> Inline = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "abbr", "b", "bdi", "bdo", "br", "cite", "code", "data", "dfn", "em", "i", "img", "input", "kbd", "label", "mark", "q", "s", "samp",
        "small", "span", "strong", "sub", "sup", "time", "u", "var", "wbr", "del", "ins", "button", "select", "option",
    };

    private static readonly Dictionary<string, string[]> ClosedBy = new(StringComparer.OrdinalIgnoreCase)
    {
        ["p"] = ["p", "div", "ul", "ol", "table", "h1", "h2", "h3", "h4", "h5", "h6", "pre", "blockquote", "section", "header", "footer", "form", "hr"],
        ["li"] = ["li"], ["dt"] = ["dt", "dd"], ["dd"] = ["dt", "dd"], ["option"] = ["option"],
        ["tr"] = ["tr"], ["td"] = ["td", "th", "tr"], ["th"] = ["td", "th", "tr"], ["thead"] = ["tbody", "tfoot"], ["tbody"] = ["tbody", "tfoot"],
    };

    private static readonly Regex AttrPattern = new(@"([^\s=/>""']+)(?:\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+)))?", RegexOptions.Compiled);

    public static HtmlNode Parse(string html)
    {
        var root = new HtmlNode { Name = "#root" };
        var current = root;
        var i = 0;
        var text = new StringBuilder();

        void FlushText()
        {
            if (text.Length == 0) return;
            current.Add(new HtmlNode { Text = text.ToString() });
            text.Clear();
        }

        while (i < html.Length)
        {
            if (html[i] != '<' || i + 1 >= html.Length) { text.Append(html[i++]); continue; }
            if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
            {
                FlushText();
                var end = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                if (end < 0) end = html.Length;
                current.Add(new HtmlNode { Name = "#comment", Text = html[(i + 4)..end] });
                i = Math.Min(html.Length, end + 3);
                continue;
            }
            if (html[i + 1] == '!' || html[i + 1] == '?')
            {
                FlushText();
                var end = html.IndexOf('>', i);
                if (end < 0) end = html.Length - 1;
                current.Add(new HtmlNode { Name = "!doctype", Text = html[(i + 2)..end].Trim() });
                i = end + 1;
                continue;
            }
            if (html[i + 1] == '/')
            {
                var end = html.IndexOf('>', i);
                if (end < 0) { text.Append(html[i++]); continue; }
                FlushText();
                var name = html[(i + 2)..end].Trim().ToLowerInvariant();
                for (var n = current; n is not null && n != root; n = n.Parent)
                    if (n.Name == name) { current = n.Parent!; break; }
                i = end + 1;
                continue;
            }
            if (!char.IsLetter(html[i + 1])) { text.Append(html[i++]); continue; }

            // Start tag: find its end, skipping quoted attribute values.
            var j = i + 1;
            char quote = '\0';
            while (j < html.Length && (quote != '\0' || html[j] != '>'))
            {
                if (quote != '\0') { if (html[j] == quote) quote = '\0'; }
                else if (html[j] is '"' or '\'') quote = html[j];
                j++;
            }
            FlushText();
            var inner = html[(i + 1)..Math.Min(j, html.Length)];
            var selfClosing = inner.EndsWith('/');
            if (selfClosing) inner = inner[..^1];
            var space = inner.IndexOfAny([' ', '\t', '\n', '\r']);
            var tag = (space < 0 ? inner : inner[..space]).ToLowerInvariant();
            var node = new HtmlNode { Name = tag };
            if (space >= 0)
                foreach (Match m in AttrPattern.Matches(inner[space..]))
                    node.Attrs.Add((m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Success ? m.Groups[4].Value : null));
            i = Math.Min(html.Length, j + 1);

            while (current != root && ClosedBy.TryGetValue(current.Name!, out var closers) && closers.Contains(tag)) current = current.Parent!;
            current.Add(node);

            if (Raw.Contains(tag) && !selfClosing)
            {
                var close = html.IndexOf("</" + tag, i, StringComparison.OrdinalIgnoreCase);
                if (close < 0) close = html.Length;
                node.Text = html[i..close];
                var gt = html.IndexOf('>', close);
                i = gt < 0 ? html.Length : gt + 1;
            }
            else if (!Void.Contains(tag) && !selfClosing) current = node;
        }
        FlushText();
        return root;
    }

    private void Add(HtmlNode child) { child.Parent = this; Children.Add(child); }

    public string StartTag() =>
        "<" + Name + string.Concat(Attrs.Select(a => a.Value is null ? " " + a.Name : $" {a.Name}=\"{a.Value.Replace("\"", "&quot;")}\"")) + ">";

    public bool IsInline => IsText || Name is "#comment" || Name is not null && Inline.Contains(Name);

    /// <summary>All the text inside, decoded.</summary>
    public string InnerText() =>
        IsText ? WebUtility.HtmlDecode(Text)
        : Name is not null && Raw.Contains(Name) ? WebUtility.HtmlDecode(Regex.Replace(Text, "<[^>]*>", ""))
        : string.Concat(Children.Select(c => c.Name == "#comment" ? "" : c.InnerText()));
}

/// <summary>HTML, CSS and Markdown formatters and converters, JSON Schema, and a few references.</summary>
public static class WebTools
{
    public const string Category = "Web and markdown";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    // ---------- HTML ----------

    public static string FormatHtml(string html, int indent = 2)
    {
        var sb = new StringBuilder();
        var pad = new string(' ', indent);
        void Line(int depth, string s) => sb.Append(string.Concat(Enumerable.Repeat(pad, depth))).Append(s).Append('\n');

        string InlineOf(HtmlNode n) =>
            n.IsText ? Spaces.Replace(n.Text, " ")
            : n.Name == "#comment" ? $"<!--{n.Text}-->"
            : n.Name == "!doctype" ? $"<!{n.Text}>"
            : HtmlNode.Void.Contains(n.Name!) ? n.StartTag()
            : HtmlNode.Raw.Contains(n.Name!) ? n.StartTag() + n.Text + $"</{n.Name}>"
            : n.StartTag() + string.Concat(n.Children.Select(InlineOf)) + $"</{n.Name}>";

        void Write(HtmlNode n, int depth)
        {
            if (n.IsText)
            {
                var t = Spaces.Replace(n.Text, " ").Trim();
                if (t.Length > 0) Line(depth, t);
                return;
            }
            switch (n.Name)
            {
                case "#comment": Line(depth, $"<!--{n.Text}-->"); return;
                case "!doctype": Line(depth, $"<!{n.Text}>"); return;
            }
            if (HtmlNode.Void.Contains(n.Name!)) { Line(depth, n.StartTag()); return; }
            if (n.Name is "pre" or "textarea") { Line(depth, n.StartTag() + n.Text + $"</{n.Name}>"); return; }
            if (n.Name is "script" or "style")
            {
                var body = TextTools.SplitLines(n.Text.Trim('\n', '\r')).ToList();
                if (body.All(l => l.Trim().Length == 0)) { Line(depth, n.StartTag() + $"</{n.Name}>"); return; }
                var common = body.Where(l => l.Trim().Length > 0).Min(l => l.Length - l.TrimStart().Length);
                Line(depth, n.StartTag());
                foreach (var l in body) if (l.Trim().Length > 0) Line(depth + 1, l[common..].TrimEnd()); else sb.Append('\n');
                Line(depth, $"</{n.Name}>");
                return;
            }
            var inlineOnly = n.Children.All(c => c.IsInline && (c.IsText || c.Children.All(g => g.IsInline)));
            var flat = n.StartTag() + string.Concat(n.Children.Select(InlineOf)).Trim() + $"</{n.Name}>";
            if (inlineOnly && (flat.Length <= 100 || n.IsInline)) { Line(depth, Spaces.Replace(flat, " ")); return; }
            Line(depth, n.StartTag());
            WriteChildren(n, depth + 1);
            Line(depth, $"</{n.Name}>");
        }

        void WriteChildren(HtmlNode parent, int depth)
        {
            // Runs of inline content stay together on one line.
            var run = new StringBuilder();
            void Flush() { var t = Spaces.Replace(run.ToString(), " ").Trim(); if (t.Length > 0) Line(depth, t); run.Clear(); }
            foreach (var c in parent.Children)
            {
                if (c.IsInline && c.Name != "#comment") { run.Append(InlineOf(c)); continue; }
                Flush();
                Write(c, depth);
            }
            Flush();
        }

        WriteChildren(HtmlNode.Parse(html), 0);
        return sb.ToString().TrimEnd() + "\n";
    }

    public static string MinifyHtml(string html, bool keepComments = false)
    {
        var sb = new StringBuilder();

        void Write(HtmlNode n)
        {
            if (n.IsText) { sb.Append(Spaces.Replace(n.Text, " ")); return; }
            switch (n.Name)
            {
                case "#comment":
                    if (keepComments || n.Text.StartsWith("[if", StringComparison.Ordinal)) sb.Append("<!--").Append(n.Text).Append("-->");
                    return;
                case "!doctype": sb.Append("<!").Append(n.Text).Append('>'); return;
            }
            sb.Append(n.StartTag());
            if (HtmlNode.Void.Contains(n.Name!)) return;
            if (HtmlNode.Raw.Contains(n.Name!))
                sb.Append(n.Name == "style" ? MinifyCss(n.Text) : n.Name == "script" ? n.Text.Trim() : n.Text);
            else
                for (var i = 0; i < n.Children.Count; i++)
                {
                    var c = n.Children[i];
                    if (c.IsText && c.Text.Trim().Length == 0)
                    {
                        // Whitespace only matters between two inline things.
                        var before = i > 0 ? n.Children[i - 1] : null;
                        var after = i + 1 < n.Children.Count ? n.Children[i + 1] : null;
                        if (before is null || after is null || !before.IsInline || !after.IsInline) continue;
                    }
                    Write(c);
                }
            sb.Append("</").Append(n.Name).Append('>');
        }

        foreach (var c in HtmlNode.Parse(html).Children)
            if (!(c.IsText && c.Text.Trim().Length == 0)) Write(c);
        return sb.ToString().Trim();
    }

    public static string HtmlToMarkdown(string html)
    {
        static string Esc(string s) => Regex.Replace(s, @"([\\`*_])", @"\$1");

        string Inline(IEnumerable<HtmlNode> nodes) => string.Concat(nodes.Select(Md));

        string Md(HtmlNode n)
        {
            if (n.IsText) return Esc(Spaces.Replace(WebUtility.HtmlDecode(n.Text), " "));
            switch (n.Name)
            {
                case "#comment" or "!doctype" or "script" or "style" or "head" or "title" or "noscript" or "template": return "";
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    return $"\n\n{new string('#', n.Name[1] - '0')} {Inline(n.Children).Trim()}\n\n";
                case "br": return "  \n";
                case "hr": return "\n\n---\n\n";
                case "strong" or "b": return Wrap("**", Inline(n.Children));
                case "em" or "i": return Wrap("*", Inline(n.Children));
                case "del" or "s" or "strike": return Wrap("~~", Inline(n.Children));
                case "code": return "`" + n.InnerText().Replace("`", "\\`") + "`";
                case "a":
                    var href = n.Attr("href");
                    var label = Inline(n.Children).Trim();
                    if (string.IsNullOrEmpty(href)) return label;
                    var title = n.Attr("title");
                    return $"[{(label.Length == 0 ? href : label)}]({href.Replace(" ", "%20")}{(string.IsNullOrEmpty(title) ? "" : $" \"{title}\"")})";
                case "img":
                    return $"![{n.Attr("alt") ?? ""}]({(n.Attr("src") ?? "").Replace(" ", "%20")})";
                case "pre":
                    var lang = Regex.Match(n.Text, @"class\s*=\s*[""'][^""']*\blang(?:uage)?-([\w+#-]+)").Groups[1].Value;
                    var code = n.InnerText().Trim('\n', '\r');
                    var fence = code.Contains("```") ? "~~~" : "```";
                    return $"\n\n{fence}{lang}\n{code}\n{fence}\n\n";
                case "blockquote":
                    var inner = Tidy(Inline(n.Children));
                    return "\n\n" + string.Join("\n", TextTools.SplitLines(inner).Select(l => l.Length == 0 ? ">" : "> " + l)) + "\n\n";
                case "ul" or "ol":
                    return "\n\n" + List(n) + "\n\n";
                case "table":
                    return "\n\n" + Table(n) + "\n\n";
                case "p" or "div" or "section" or "article" or "header" or "footer" or "main" or "nav" or "aside" or "figure" or "figcaption" or "form" or "dl" or "dd" or "dt":
                    return "\n\n" + Inline(n.Children) + "\n\n";
                default:
                    return Inline(n.Children);
            }
        }

        static string Wrap(string mark, string s)
        {
            var t = s.Trim();
            if (t.Length == 0) return s;
            var lead = s.Length - s.TrimStart().Length > 0 ? " " : "";
            var trail = s.Length - s.TrimEnd().Length > 0 ? " " : "";
            return lead + mark + t + mark + trail;
        }

        string List(HtmlNode list)
        {
            var lines = new List<string>();
            var n = int.TryParse(list.Attr("start"), NumberStyles.Integer, Inv, out var start) ? start : 1;
            foreach (var li in list.Children.Where(c => c.Name == "li"))
            {
                var marker = list.Name == "ol" ? $"{n++}. " : "- ";
                var body = Tidy(Inline(li.Children));
                var bodyLines = TextTools.SplitLines(body);
                lines.Add(marker + (bodyLines.Count > 0 ? bodyLines[0] : ""));
                foreach (var l in bodyLines.Skip(1).Where(l => l.Length > 0)) lines.Add(new string(' ', marker.Length) + l);
            }
            return string.Join("\n", lines);
        }

        string Table(HtmlNode table)
        {
            var rows = new List<List<string>>();
            void Collect(HtmlNode node)
            {
                foreach (var c in node.Children)
                {
                    if (c.Name == "tr") rows.Add(c.Children.Where(x => x.Name is "td" or "th").Select(x => Tidy(Inline(x.Children)).Replace("\n", " ").Replace("|", "\\|")).ToList());
                    else if (c.Name is "thead" or "tbody" or "tfoot") Collect(c);
                }
            }
            Collect(table);
            if (rows.Count == 0) return "";
            var width = rows.Max(r => r.Count);
            foreach (var r in rows) while (r.Count < width) r.Add("");
            var sb = new StringBuilder();
            sb.Append("| ").Append(string.Join(" | ", rows[0])).Append(" |\n|").Append(string.Concat(Enumerable.Repeat(" --- |", width))).Append('\n');
            foreach (var r in rows.Skip(1)) sb.Append("| ").Append(string.Join(" | ", r)).Append(" |\n");
            return sb.ToString().TrimEnd();
        }

        var root = HtmlNode.Parse(html);
        var body = FindFirst(root, "body") ?? root;
        return Tidy(Md(body)) + "\n";
    }

    private static HtmlNode? FindFirst(HtmlNode n, string name)
    {
        if (n.Name == name) return n;
        foreach (var c in n.Children) if (FindFirst(c, name) is { } f) return f;
        return null;
    }

    /// <summary>Trims each line's trailing spaces (keeping hard breaks) and keeps at most one blank line in a row.</summary>
    private static string Tidy(string md)
    {
        var lines = TextTools.SplitLines(md).Select(l => l.EndsWith("  ", StringComparison.Ordinal) && l.Trim().Length > 0 ? l.TrimEnd() + "  " : l.TrimEnd());
        var text = string.Join("\n", lines.Select(l => l.StartsWith(' ') && !Regex.IsMatch(l, @"^\s+([-*]|\d+\.|>)\s|^ {2,}\S") ? l.TrimStart() : l));
        return Regex.Replace(text, @"\n{3,}", "\n\n").Trim('\n');
    }

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

    public static string MarkdownToHtml(string md, bool page, string title)
    {
        var body = Markdown.ToHtml(md, Pipeline);
        if (!page) return body;
        return $"<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n" +
               $"<title>{WebUtility.HtmlEncode(title)}</title>\n<style>body{{max-width:760px;margin:40px auto;padding:0 16px;font:16px/1.6 system-ui,sans-serif}}" +
               "pre{background:#f4f4f5;padding:12px;overflow:auto}code{font-family:ui-monospace,monospace}table{border-collapse:collapse}td,th{border:1px solid #ddd;padding:6px 10px}</style>\n" +
               $"</head>\n<body>\n{body}</body>\n</html>\n";
    }

    /// <summary>GitHub-style heading anchors.</summary>
    public static string Anchor(string heading, Dictionary<string, int> seen)
    {
        var slug = Regex.Replace(heading.Trim().ToLowerInvariant(), @"[^\p{L}\p{Nd}\s_-]", "").Replace(' ', '-');
        if (seen.TryGetValue(slug, out var n)) { seen[slug] = n + 1; return $"{slug}-{n + 1}"; }
        seen[slug] = 0;
        return slug;
    }

    public static string Toc(string md, int maxDepth, bool numbered)
    {
        var doc = Markdown.Parse(md, Pipeline);
        var headings = doc.Descendants<HeadingBlock>().Where(h => h.Level <= maxDepth).ToList();
        if (headings.Count == 0) throw new ToolException("There are no headings (lines starting with #) in the text.");
        var top = headings.Min(h => h.Level);
        var seen = new Dictionary<string, int>();
        var counters = new int[7];
        var sb = new StringBuilder();
        foreach (var h in headings)
        {
            var text = PlainInline(h.Inline);
            var depth = h.Level - top;
            counters[depth]++;
            for (var d = depth + 1; d < counters.Length; d++) counters[d] = 0;
            sb.Append(new string(' ', depth * (numbered ? 3 : 2))).Append(numbered ? $"{counters[depth]}. " : "- ").Append($"[{text}](#{Anchor(text, seen)})\n");
        }
        return sb.ToString().TrimEnd();
    }

    private static string PlainInline(Markdig.Syntax.Inlines.ContainerInline? inline)
    {
        if (inline is null) return "";
        var sb = new StringBuilder();
        foreach (var x in inline.Descendants())
            switch (x)
            {
                case Markdig.Syntax.Inlines.LiteralInline lit: sb.Append(lit.Content.ToString()); break;
                case Markdig.Syntax.Inlines.CodeInline code: sb.Append(code.Content); break;
            }
        return sb.ToString().Trim();
    }

    /// <summary>Tidies Markdown without changing what it says: one style of bullet, spaced headings, no runs of blank lines.</summary>
    public static string FormatMarkdown(string md, string bullet)
    {
        var lines = TextTools.SplitLines(md);
        var output = new List<string>();
        string? fence = null;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            var fenceMatch = Regex.Match(line, @"^\s*(`{3,}|~{3,})");
            if (fence is not null)
            {
                output.Add(raw.TrimEnd('\r'));
                if (fenceMatch.Success && fenceMatch.Groups[1].Value.StartsWith(fence, StringComparison.Ordinal) && line.Trim().Trim(fence[0]).Length == 0) fence = null;
                continue;
            }
            if (fenceMatch.Success)
            {
                fence = fenceMatch.Groups[1].Value;
                if (output.Count > 0 && output[^1].Length > 0) output.Add("");
                output.Add(line);
                continue;
            }
            if (raw.EndsWith("  ", StringComparison.Ordinal) && line.Length > 0) line += "  "; // hard break
            var heading = Regex.Match(line, @"^(#{1,6})\s*(.*?)\s*#*\s*$");
            if (heading.Success && line.StartsWith('#'))
            {
                if (output.Count > 0 && output[^1].Length > 0) output.Add("");
                output.Add($"{heading.Groups[1].Value} {heading.Groups[2].Value}");
                output.Add("");
                continue;
            }
            line = Regex.Replace(line, @"^(\s*)[*+-]\s+", m => m.Groups[1].Value + bullet + " ");
            if (line.Length == 0 && output.Count > 0 && output[^1].Length == 0) continue;
            output.Add(line);
        }
        return string.Join("\n", output).Trim('\n') + "\n";
    }

    // ---------- CSS ----------

    /// <summary>Splits CSS into strings, comments and the rest, so edits never touch the inside of a string.</summary>
    private static IEnumerable<(char Kind, string Text)> CssTokens(string css)
    {
        var i = 0;
        var other = new StringBuilder();
        while (i < css.Length)
        {
            if (css[i] == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                if (other.Length > 0) { yield return ('o', other.ToString()); other.Clear(); }
                var end = css.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? css.Length : end + 2;
                yield return ('c', css[i..end]);
                i = end;
            }
            else if (css[i] is '"' or '\'')
            {
                if (other.Length > 0) { yield return ('o', other.ToString()); other.Clear(); }
                var q = css[i];
                var j = i + 1;
                while (j < css.Length && css[j] != q) j += css[j] == '\\' ? 2 : 1;
                j = Math.Min(css.Length, j + 1);
                yield return ('s', css[i..j]);
                i = j;
            }
            else other.Append(css[i++]);
        }
        if (other.Length > 0) yield return ('o', other.ToString());
    }

    public static string MinifyCss(string css)
    {
        var sb = new StringBuilder();
        foreach (var (kind, text) in CssTokens(css))
            switch (kind)
            {
                case 'c': if (text.StartsWith("/*!", StringComparison.Ordinal)) sb.Append(text); break;
                case 's': sb.Append(text); break;
                default:
                    var t = Spaces.Replace(text, " ");
                    t = Regex.Replace(t, @"\s*([{};,])\s*", "$1");
                    t = Regex.Replace(t, @":\s+", ":");
                    t = Regex.Replace(t, @"\s+!important", "!important");
                    sb.Append(t);
                    break;
            }
        var result = Regex.Replace(sb.ToString(), ";}", "}");
        return result.Trim();
    }

    public static string FormatCss(string css, int indent = 2)
    {
        var flat = new StringBuilder();
        var comments = new List<string>();
        foreach (var (kind, text) in CssTokens(css))
        {
            if (kind == 'c') { comments.Add(text); flat.Append('\u0001'); }
            else flat.Append(kind == 's' ? text.Replace("{", "\u0002").Replace("}", "\u0003").Replace(";", "\u0004") : text);
        }
        var src = Regex.Replace(Spaces.Replace(flat.ToString(), " "), @"\s*([{};])\s*", "$1");
        var sb = new StringBuilder();
        var depth = 0;
        var buffer = new StringBuilder();
        var commentIndex = 0;
        string Pad() => new(' ', depth * indent);

        void Emit(string line) => sb.Append(Pad()).Append(line).Append('\n');

        string Restore(string s)
        {
            var r = new StringBuilder();
            foreach (var ch in s)
                r.Append(ch switch { '\u0001' => comments[commentIndex++], '\u0002' => "{", '\u0003' => "}", '\u0004' => ";", _ => ch.ToString() });
            return r.ToString();
        }

        string Declaration(string d)
        {
            var colon = d.IndexOf(':');
            return colon > 0 ? d[..colon].Trim() + ": " + d[(colon + 1)..].Trim() : d.Trim();
        }

        void FlushComments()
        {
            var s = buffer.ToString();
            while (s.StartsWith('\u0001')) { Emit(Restore("\u0001")); s = s[1..].TrimStart(); }
            buffer.Clear().Append(s);
        }

        foreach (var ch in src)
        {
            switch (ch)
            {
                case '{':
                    FlushComments();
                    var selector = Regex.Replace(buffer.ToString().Trim(), @"\s*,\s*", ", ");
                    Emit(Restore(selector) + " {");
                    buffer.Clear();
                    depth++;
                    break;
                case ';':
                    FlushComments();
                    var decl = buffer.ToString().Trim();
                    if (decl.Length > 0) Emit(Restore(decl.StartsWith('@') ? decl : Declaration(decl)) + ";");
                    buffer.Clear();
                    break;
                case '}':
                    FlushComments();
                    var last = buffer.ToString().Trim();
                    if (last.Length > 0) Emit(Restore(Declaration(last)) + ";");
                    buffer.Clear();
                    depth = Math.Max(0, depth - 1);
                    Emit("}");
                    if (depth == 0) sb.Append('\n');
                    break;
                default:
                    buffer.Append(ch);
                    break;
            }
        }
        FlushComments();
        if (buffer.ToString().Trim().Length > 0) Emit(Restore(buffer.ToString().Trim()));
        return Regex.Replace(sb.ToString(), @"\n{3,}", "\n\n").TrimEnd() + "\n";
    }

    // ---------- JSON Schema ----------

    public static string JsonSchema(string json, bool required, string title)
    {
        JsonNode? node;
        try { node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException e) { throw new ToolException("That is not valid JSON: " + e.Message); }
        var schema = Infer(node, required);
        var root = new JsonObject { ["$schema"] = "https://json-schema.org/draft/2020-12/schema" };
        if (title.Trim().Length > 0) root["title"] = title.Trim();
        foreach (var kv in schema) root[kv.Key] = kv.Value?.DeepClone();
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static JsonObject Infer(JsonNode? node, bool required)
    {
        switch (node)
        {
            case null: return new JsonObject { ["type"] = "null" };
            case JsonObject o:
                var props = new JsonObject();
                foreach (var kv in o) props[kv.Key] = Infer(kv.Value, required);
                var s = new JsonObject { ["type"] = "object", ["properties"] = props };
                if (required && o.Count > 0) s["required"] = new JsonArray(o.Select(kv => (JsonNode?)kv.Key).ToArray());
                return s;
            case JsonArray a:
                var arr = new JsonObject { ["type"] = "array" };
                if (a.Count > 0) arr["items"] = a.Select(x => Infer(x, required)).Aggregate(Merge);
                return arr;
            case JsonValue v:
                var kind = v.GetValueKind();
                return new JsonObject
                {
                    ["type"] = kind switch
                    {
                        JsonValueKind.String => "string",
                        JsonValueKind.True or JsonValueKind.False => "boolean",
                        JsonValueKind.Number => v.TryGetValue<long>(out _) || (v.TryGetValue<double>(out var d) && d == Math.Floor(d) && Math.Abs(d) < 9e15) ? "integer" : "number",
                        _ => "null",
                    },
                };
            default: return new JsonObject();
        }
    }

    /// <summary>One schema that fits both: used for the items of an array.</summary>
    private static JsonObject Merge(JsonObject a, JsonObject b)
    {
        static List<string> Types(JsonObject s) => s["type"] is JsonArray arr ? arr.Select(x => x!.GetValue<string>()).ToList() : [s["type"]!.GetValue<string>()];
        var ta = Types(a);
        var tb = Types(b);
        if (ta.Contains("integer") && tb.Contains("number")) ta[ta.IndexOf("integer")] = "number";
        if (tb.Contains("integer") && ta.Contains("number")) tb[tb.IndexOf("integer")] = "number";
        var types = ta.Concat(tb).Distinct().ToList();
        var result = new JsonObject { ["type"] = types.Count == 1 ? types[0] : new JsonArray(types.Select(t => (JsonNode?)t).ToArray()) };
        if (a["properties"] is JsonObject pa && b["properties"] is JsonObject pb)
        {
            var props = new JsonObject();
            foreach (var key in pa.Select(k => k.Key).Concat(pb.Select(k => k.Key)).Distinct())
                props[key] = pa[key] is JsonObject x && pb[key] is JsonObject y ? (JsonNode)Merge(x, y) : (pa[key] ?? pb[key])!.DeepClone();
            result["properties"] = props;
            var ra = a["required"] is JsonArray r1 ? r1.Select(x => x!.GetValue<string>()).ToHashSet() : null;
            var rb = b["required"] is JsonArray r2 ? r2.Select(x => x!.GetValue<string>()).ToHashSet() : null;
            if (ra is not null && rb is not null)
            {
                ra.IntersectWith(rb);
                if (ra.Count > 0) result["required"] = new JsonArray(ra.Select(x => (JsonNode?)x).ToArray());
            }
        }
        else if (a["properties"] is not null || b["properties"] is not null)
        {
            var withProps = a["properties"] is not null ? a : b;
            result["properties"] = withProps["properties"]!.DeepClone();
        }
        if (a["items"] is JsonObject ia && b["items"] is JsonObject ib) result["items"] = Merge(ia, ib);
        else if ((a["items"] ?? b["items"]) is { } items) result["items"] = items.DeepClone();
        return result;
    }

    // ---------- ASCII tables ----------

    public static List<List<string>> ReadDelimited(string text)
    {
        var lines = TextTools.SplitLines(text.Trim('\n', '\r')).Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0) throw new ToolException("Paste some rows: comma, tab, semicolon or | separated.");
        var first = lines[0];
        var delimiter = new[] { '\t', '|', ';', ',' }.OrderByDescending(d => first.Count(c => c == d)).First();
        var rows = new List<List<string>>();
        foreach (var line in lines)
        {
            if (delimiter == '|' && Regex.IsMatch(line, @"^\s*\|?\s*:?-{2,}")) continue; // Markdown separator row
            var cells = new List<string>();
            var cell = new StringBuilder();
            var quoted = false;
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else cell.Append(c);
                }
                else if (c == '"' && cell.ToString().Trim().Length == 0) { cell.Clear(); quoted = true; }
                else if (c == delimiter) { cells.Add(cell.ToString().Trim()); cell.Clear(); }
                else cell.Append(c);
            }
            cells.Add(cell.ToString().Trim());
            if (delimiter == '|')
            {
                if (cells.Count > 0 && cells[0].Length == 0 && line.TrimStart().StartsWith('|')) cells.RemoveAt(0);
                if (cells.Count > 0 && cells[^1].Length == 0 && line.TrimEnd().EndsWith('|')) cells.RemoveAt(cells.Count - 1);
            }
            rows.Add(cells);
        }
        var width = rows.Max(r => r.Count);
        foreach (var r in rows) while (r.Count < width) r.Add("");
        return rows;
    }

    public static string AsciiTable(List<List<string>> rows, string style, bool header)
    {
        var width = rows[0].Count;
        var widths = Enumerable.Range(0, width).Select(c => Math.Max(1, rows.Max(r => r[c].Length))).ToArray();
        var numeric = Enumerable.Range(0, width).Select(c => rows.Skip(header ? 1 : 0).All(r => r[c].Length == 0 || double.TryParse(r[c], NumberStyles.Any, Inv, out _))).ToArray();
        string Cell(string s, int c) => numeric[c] ? s.PadLeft(widths[c]) : s.PadRight(widths[c]);
        var sb = new StringBuilder();
        if (style == "markdown")
        {
            sb.Append("| ").Append(string.Join(" | ", rows[0].Select(Cell))).Append(" |\n");
            sb.Append('|').Append(string.Join("|", widths.Select((w, c) => numeric[c] ? new string('-', w + 1) + ":" : new string('-', w + 2)))).Append("|\n");
            foreach (var r in rows.Skip(1)) sb.Append("| ").Append(string.Join(" | ", r.Select(Cell))).Append(" |\n");
            return sb.ToString().TrimEnd();
        }
        var u = style == "unicode";
        string Rule(char l, char m, char r) => l + string.Join(m.ToString(), widths.Select(w => new string(u ? '─' : '-', w + 2))) + r;
        string Row(List<string> r) => (u ? "│ " : "| ") + string.Join(u ? " │ " : " | ", r.Select(Cell)) + (u ? " │" : " |");
        sb.Append(u ? Rule('┌', '┬', '┐') : Rule('+', '+', '+')).Append('\n');
        for (var i = 0; i < rows.Count; i++)
        {
            sb.Append(Row(rows[i])).Append('\n');
            if (i == 0 && header && rows.Count > 1) sb.Append(u ? Rule('├', '┼', '┤') : Rule('+', '+', '+')).Append('\n');
        }
        sb.Append(u ? Rule('└', '┴', '┘') : Rule('+', '+', '+'));
        return sb.ToString();
    }

    // ---------- references ----------

    public static readonly (string Name, string Kind, string Meaning)[] Headers =
    [
        ("Accept", "request", "Media types the client can handle, e.g. application/json."),
        ("Accept-Encoding", "request", "Compression the client understands: gzip, br, deflate."),
        ("Accept-Language", "request", "Preferred languages, e.g. en-GB,en;q=0.9."),
        ("Authorization", "request", "Credentials, e.g. Bearer <token> or Basic <base64 user:pass>."),
        ("Cache-Control", "both", "Caching rules: no-store, no-cache, max-age=3600, public, private."),
        ("Connection", "both", "keep-alive or close for the TCP connection (HTTP/1.1)."),
        ("Content-Disposition", "response", "inline or attachment; filename=\"report.pdf\" to prompt a download."),
        ("Content-Encoding", "both", "Compression applied to the body: gzip, br."),
        ("Content-Length", "both", "Size of the body in bytes."),
        ("Content-Security-Policy", "response", "Which sources scripts, styles, images and frames may load from."),
        ("Content-Type", "both", "Media type of the body, e.g. application/json; charset=utf-8."),
        ("Cookie", "request", "Cookies the browser sends back to the site."),
        ("Cross-Origin-Opener-Policy", "response", "Isolates the page's browsing context from cross-origin windows."),
        ("Access-Control-Allow-Origin", "response", "CORS: which origins may read the response (* or one origin)."),
        ("Access-Control-Allow-Methods", "response", "CORS: methods allowed in the actual request."),
        ("Access-Control-Allow-Headers", "response", "CORS: request headers allowed in the actual request."),
        ("Access-Control-Allow-Credentials", "response", "CORS: true lets the browser expose the response when credentials were sent."),
        ("ETag", "response", "A version tag for the resource, used with If-None-Match."),
        ("Expires", "response", "Date after which the response is stale (Cache-Control max-age wins)."),
        ("Host", "request", "Domain (and port) the request is for. Required in HTTP/1.1."),
        ("If-Modified-Since", "request", "Only send the body if changed since this date; otherwise 304."),
        ("If-None-Match", "request", "Only send the body if the ETag differs; otherwise 304."),
        ("Last-Modified", "response", "When the resource last changed."),
        ("Location", "response", "Where to go for a redirect (3xx) or the new resource (201)."),
        ("Origin", "request", "The origin that started the request, used by CORS."),
        ("Range", "request", "Ask for part of a resource, e.g. bytes=0-1023."),
        ("Referer", "request", "The page that linked to this request."),
        ("Referrer-Policy", "response", "How much of the referrer to send: no-referrer, strict-origin-when-cross-origin."),
        ("Retry-After", "response", "Seconds (or a date) to wait before retrying, with 429 or 503."),
        ("Server", "response", "Software that handled the request."),
        ("Set-Cookie", "response", "Stores a cookie: name=value; Path; Expires; Secure; HttpOnly; SameSite."),
        ("Strict-Transport-Security", "response", "Forces HTTPS for a period: max-age=31536000; includeSubDomains."),
        ("Transfer-Encoding", "response", "chunked when the body is sent in pieces (HTTP/1.1)."),
        ("User-Agent", "request", "The client software and version."),
        ("Vary", "response", "Request headers that change the response, for caches (e.g. Accept-Encoding)."),
        ("WWW-Authenticate", "response", "How to authenticate, sent with 401."),
        ("X-Content-Type-Options", "response", "nosniff stops browsers guessing the content type."),
        ("X-Frame-Options", "response", "DENY or SAMEORIGIN to stop the page being framed (older than CSP frame-ancestors)."),
        ("X-Forwarded-For", "request", "Original client IP when behind a proxy or load balancer."),
        ("X-Requested-With", "request", "XMLHttpRequest, set by some JavaScript libraries."),
    ];

    public static readonly (string Topic, string Command, string Does)[] GitCommands =
    [
        ("setup", "git config --global user.name \"Your Name\"", "Set the name on your commits."),
        ("setup", "git config --global user.email you@example.com", "Set the email on your commits."),
        ("start", "git init", "Make the current folder a repository."),
        ("start", "git clone <url>", "Copy a repository to your computer."),
        ("daily", "git status", "See changed, staged and untracked files."),
        ("daily", "git add <file>  (or git add -A)", "Stage changes for the next commit."),
        ("daily", "git commit -m \"message\"", "Save the staged changes."),
        ("daily", "git pull", "Fetch and merge the latest changes from the remote."),
        ("daily", "git push", "Send your commits to the remote."),
        ("daily", "git diff  (git diff --staged)", "Show unstaged (or staged) changes."),
        ("branches", "git branch", "List branches."),
        ("branches", "git switch -c <name>", "Create a branch and switch to it."),
        ("branches", "git switch <name>", "Switch to a branch."),
        ("branches", "git merge <name>", "Merge a branch into the current one."),
        ("branches", "git rebase <base>", "Replay your commits on top of another branch."),
        ("branches", "git branch -d <name>", "Delete a merged branch."),
        ("branches", "git push -u origin <name>", "Push a new branch and track it."),
        ("history", "git log --oneline --graph", "Compact history with branch lines."),
        ("history", "git show <commit>", "Show one commit's changes."),
        ("history", "git blame <file>", "Who last changed each line."),
        ("undo", "git restore <file>", "Throw away unstaged changes to a file."),
        ("undo", "git restore --staged <file>", "Unstage a file, keeping the changes."),
        ("undo", "git commit --amend", "Change the last commit (before pushing)."),
        ("undo", "git revert <commit>", "Make a new commit that undoes an old one."),
        ("undo", "git reset --soft HEAD~1", "Undo the last commit, keeping its changes staged."),
        ("undo", "git reset --hard <commit>", "Move back and DISCARD later changes. Careful."),
        ("stash", "git stash  (git stash pop)", "Put changes aside (and bring them back)."),
        ("remote", "git remote -v", "List remotes."),
        ("remote", "git fetch --prune", "Download remote changes and drop deleted branches."),
        ("tags", "git tag v1.0.0  (git push --tags)", "Tag a release (and push tags)."),
        ("clean", "git clean -nd  (then -fd)", "Preview (then delete) untracked files."),
        ("fix", "git cherry-pick <commit>", "Copy one commit onto the current branch."),
        ("fix", "git reflog", "Every place HEAD has been: find lost commits."),
    ];

    // ---------- tools ----------

    public static IEnumerable<ITool> All()
    {
        var indent = new ToolParam("indent", "Indent (spaces)", ParamType.Number, "2", Min: 1, Max: 8);
        yield return new TextTool("html-formatter", "HTML formatter", Category, (t, a) => FormatHtml(t, a.Int("indent")), indent);
        yield return new TextTool("html-minifier", "HTML minifier", Category, (t, a) => MinifyHtml(t, a.Bool("comments")),
            new ToolParam("comments", "Keep comments", ParamType.Bool, "false"));
        yield return new TextTool("css-formatter", "CSS formatter", Category, (t, a) => FormatCss(t, a.Int("indent")), indent);
        yield return new TextTool("css-minifier", "CSS minifier", Category, (t, _) => MinifyCss(t));
        yield return new TextTool("html-to-markdown", "HTML to Markdown", Category, (t, _) => HtmlToMarkdown(t));
        yield return new TextTool("markdown-to-html", "Markdown to HTML", Category, (t, a) => MarkdownToHtml(t, a.Bool("page"), a.Text("title")),
            new ToolParam("page", "Full page", ParamType.Bool, "false"), new ToolParam("title", "Page title", ParamType.Text, "Document"));
        yield return new TextTool("markdown-preview", "Markdown preview (HTML)", Category, (t, _) => MarkdownToHtml(t, true, "Preview"));
        yield return new TextTool("markdown-toc", "Markdown table of contents", Category, (t, a) => Toc(t, a.Int("depth"), a.Bool("numbered")),
            new ToolParam("depth", "Deepest heading", ParamType.Number, "3", Min: 1, Max: 6), new ToolParam("numbered", "Numbered", ParamType.Bool, "false"));
        yield return new TextTool("markdown-formatter", "Markdown formatter", Category, (t, a) => FormatMarkdown(t, a.Choice("bullet")),
            new ToolParam("bullet", "Bullet", ParamType.Choice, "-", ["-", "*", "+"]));
        yield return new TextTool("json-schema", "JSON Schema from an example", DevTools.Category, (t, a) => JsonSchema(t, a.Bool("required"), a.Text("title")),
            new ToolParam("required", "Mark every field required", ParamType.Bool, "true"), new ToolParam("title", "Title", ParamType.Text, ""));
        yield return new TextTool("ascii-table", "Text table", DevTools.Category, (t, a) => AsciiTable(ReadDelimited(t), a.Choice("style"), a.Bool("header")),
            new ToolParam("style", "Style", ParamType.Choice, "unicode", ["unicode", "ascii", "markdown"]), new ToolParam("header", "First row is a header", ParamType.Bool, "true"));
        yield return new TextTool("http-headers-reference", "HTTP headers", NetTools.Category, (t, _) =>
        {
            var q = t.Trim();
            var hits = Headers.Where(h => q.Length == 0 || h.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || h.Meaning.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            return hits.Count == 0 ? "No header matches that." : string.Join("\n", hits.Select(h => $"{h.Name} ({h.Kind}): {h.Meaning}"));
        });
        yield return new TextTool("git-commands", "Git commands", DevTools.Category, (t, _) =>
        {
            var q = t.Trim();
            var hits = GitCommands.Where(g => q.Length == 0 || g.Topic.Contains(q, StringComparison.OrdinalIgnoreCase) || g.Command.Contains(q, StringComparison.OrdinalIgnoreCase) || g.Does.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            return hits.Count == 0 ? "No command matches that." : string.Join("\n\n", hits.GroupBy(g => g.Topic).Select(g => g.Key.ToUpperInvariant() + "\n" + string.Join("\n", g.Select(x => $"{x.Command}\n  {x.Does}"))));
        });
    }
}
