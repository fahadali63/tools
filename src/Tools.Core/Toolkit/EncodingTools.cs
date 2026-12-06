using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tools.Core.Toolkit;

/// <summary>Encoders and decoders: Base64, Base32, hex, URL, HTML, ROT13, Morse, binary, Unicode escapes, JSON strings.</summary>
public static class EncodingTools
{
    public const string Category = "Encode and decode";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static ToolParam Mode(string def = "encode") => new("mode", "Mode", ParamType.Choice, def, ["encode", "decode"]);

    public static IEnumerable<ITool> All()
    {
        yield return new TextTool("base64", "Base64 encode and decode", Category,
            (s, a) => a.Choice("mode") == "encode" ? Base64Encode(s, a.Bool("urlSafe")) : Base64Decode(s),
            Mode(), new ToolParam("urlSafe", "URL safe", ParamType.Bool, "false"));
        yield return new TextTool("base64-decode", "Base64 decode", Category, (s, _) => Base64Decode(s));
        yield return new TextTool("base32-encoder", "Base32 encode and decode", Category,
            (s, a) => a.Choice("mode") == "encode" ? Base32.Encode(Encoding.UTF8.GetBytes(s)) : Decode(Base32.Decode(s)), Mode());
        yield return new TextTool("hex-encoder", "Text to hex", Category,
            (s, a) => HexEncode(Encoding.UTF8.GetBytes(s), a.Text("separator")),
            new ToolParam("separator", "Separator", ParamType.Text, " "));
        yield return new TextTool("hex-decoder", "Hex to text", Category, (s, _) => Decode(HexDecode(s)));
        yield return new TextTool("url-encoder", "URL encode", Category, (s, _) => Uri.EscapeDataString(s));
        yield return new TextTool("url-decoder", "URL decode", Category, (s, _) => UrlDecode(s));
        yield return new TextTool("html-entities", "HTML entities encode", Category,
            (s, a) => HtmlEncode(s, a.Bool("allNonAscii")),
            new ToolParam("allNonAscii", "Encode every non-ASCII character", ParamType.Bool, "false"));
        yield return new TextTool("html-decode", "HTML entities decode", Category, (s, _) => WebUtility.HtmlDecode(s));
        yield return new TextTool("rot13", "ROT13", Category, (s, _) => Rot13(s));
        yield return new TextTool("morse-code", "Morse code", Category,
            (s, a) => a.Choice("mode") == "encode" ? Morse.Encode(s) : Morse.Decode(s), Mode());
        yield return new TextTool("binary-converter", "Text to binary", Category,
            (s, a) => a.Choice("mode") == "encode" ? string.Join(' ', Encoding.UTF8.GetBytes(s).Select(b => Convert.ToString(b, 2).PadLeft(8, '0'))) : Decode(ParseBytes(s, 2)), Mode());
        yield return new TextTool("octal-converter", "Text to octal", Category,
            (s, a) => a.Choice("mode") == "encode" ? string.Join(' ', Encoding.UTF8.GetBytes(s).Select(b => Convert.ToString(b, 8).PadLeft(3, '0'))) : Decode(ParseBytes(s, 8)), Mode());
        yield return new TextTool("ascii-converter", "Text to character codes", Category,
            (s, a) => a.Choice("mode") == "encode" ? string.Join(' ', s.EnumerateRunes().Select(r => r.Value)) : FromCodePoints(s, 10), Mode());
        yield return new TextTool("code-point-converter", "Unicode code points", Category,
            (s, a) => a.Choice("mode") == "encode" ? string.Join(' ', s.EnumerateRunes().Select(r => $"U+{r.Value:X4}")) : FromCodePoints(s, 16), Mode());
        yield return new TextTool("unicode-converter", "Unicode escapes", Category,
            (s, a) => a.Choice("mode") == "encode" ? UnicodeEscape(s, a.Choice("style")) : UnicodeUnescape(s), Mode(),
            new ToolParam("style", "Style", ParamType.Choice, "js", ["js", "css", "html", "python"]));
        yield return new TextTool("unicode-inspector", "Unicode inspector", Category, (s, _) => InspectUnicode(s));
        yield return new TextTool("json-escape", "JSON escape", Category, (s, _) => JsonSerializer.Serialize(s, Relaxed)[1..^1]);
        yield return new TextTool("json-unescape", "JSON unescape", Category, (s, _) => JsonUnescape(s));
        yield return new TextTool("regex-escape", "Regex escape", Category, (s, _) => Regex.Escape(s));
    }

    private static string Decode(byte[] bytes)
    {
        try { return Utf8.GetString(bytes); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }

    public static string Base64Encode(string s, bool urlSafe)
    {
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        return urlSafe ? b64.TrimEnd('=').Replace('+', '-').Replace('/', '_') : b64;
    }

    public static byte[] Base64Bytes(string s)
    {
        var clean = Regex.Replace(s.Trim(), @"^data:[^,]*,", "");
        clean = Regex.Replace(clean, @"\s", "").Replace('-', '+').Replace('_', '/');
        clean = clean.PadRight(clean.Length + (4 - clean.Length % 4) % 4, '=');
        try { return Convert.FromBase64String(clean); }
        catch (FormatException) { throw new ToolException("That is not valid Base64."); }
    }

    public static string Base64Decode(string s) => Decode(Base64Bytes(s));

    public static string HexEncode(byte[] bytes, string separator) => string.Join(separator, bytes.Select(b => b.ToString("x2")));

    public static byte[] HexDecode(string s)
    {
        var clean = Regex.Replace(s, @"0x|\\x|[\s:,-]", "", RegexOptions.IgnoreCase);
        if (clean.Length % 2 != 0 || !Regex.IsMatch(clean, "^[0-9a-fA-F]*$")) throw new ToolException("That is not valid hex.");
        return Convert.FromHexString(clean);
    }

    private static string UrlDecode(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); }
        catch (UriFormatException) { throw new ToolException("That text has broken % escapes."); }
    }

    public static string HtmlEncode(string s, bool allNonAscii)
    {
        var encoded = WebUtility.HtmlEncode(s);
        if (!allNonAscii) return encoded;
        var sb = new StringBuilder();
        foreach (var r in encoded.EnumerateRunes())
            sb.Append(r.Value > 127 ? $"&#{r.Value};" : r.ToString());
        return sb.ToString();
    }

    public static string Rot13(string s) => string.Concat(s.Select(c =>
        c is >= 'a' and <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) :
        c is >= 'A' and <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c));

    private static byte[] ParseBytes(string s, int radix)
    {
        try
        {
            return s.Split([' ', ',', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries)
                .Select(t => Convert.ToByte(t, radix)).ToArray();
        }
        catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
        {
            throw new ToolException($"Every group must be a byte in base {radix}.");
        }
    }

    private static string FromCodePoints(string s, int radix)
    {
        var sb = new StringBuilder();
        foreach (var token in s.Split([' ', ',', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var t = Regex.Replace(token, "^(U\\+|0x|\\\\u|&#x|&#)", "", RegexOptions.IgnoreCase).TrimEnd(';');
            if (!int.TryParse(t, radix == 16 ? NumberStyles.HexNumber : NumberStyles.Integer, CultureInfo.InvariantCulture, out var cp) || !Rune.IsValid(cp))
                throw new ToolException($"\"{token}\" is not a valid character code.");
            sb.Append(char.ConvertFromUtf32(cp));
        }
        return sb.ToString();
    }

    public static string UnicodeEscape(string s, string style)
    {
        var sb = new StringBuilder();
        foreach (var r in s.EnumerateRunes())
        {
            if (r.Value < 128 && r.Value >= 32) { sb.Append((char)r.Value); continue; }
            sb.Append(style switch
            {
                "css" => $"\\{r.Value:X} ",
                "html" => $"&#x{r.Value:X};",
                "python" => r.Value > 0xFFFF ? $"\\U{r.Value:X8}" : $"\\u{r.Value:X4}",
                _ => r.Value > 0xFFFF ? "\\u{" + r.Value.ToString("X") + "}" : $"\\u{r.Value:X4}",
            });
        }
        return sb.ToString();
    }

    public static string UnicodeUnescape(string s)
    {
        s = Regex.Replace(s, @"\\u\{([0-9a-fA-F]{1,6})\}|\\U([0-9a-fA-F]{8})|&#x([0-9a-fA-F]+);|&#(\d+);", m =>
        {
            var hex = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
            var cp = m.Groups[4].Success ? int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture) : int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Rune.IsValid(cp) ? char.ConvertFromUtf32(cp) : m.Value;
        });
        // \uD83D\uDE00 pairs decode naturally as two UTF-16 units.
        return Regex.Replace(s, @"\\u([0-9a-fA-F]{4})", m => ((char)int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString());
    }

    private static string InspectUnicode(string s)
    {
        var sb = new StringBuilder();
        foreach (var r in s.EnumerateRunes())
        {
            var utf8 = new byte[4];
            var n = r.EncodeToUtf8(utf8);
            var shown = Rune.IsControl(r) || Rune.IsWhiteSpace(r) ? "·" : r.ToString();
            sb.AppendLine($"{shown}\tU+{r.Value:X4}\t{Rune.GetUnicodeCategory(r)}\tUTF-8: {HexEncode(utf8[..n], " ")}");
        }
        return sb.ToString().TrimEnd();
    }

    private static string JsonUnescape(string s)
    {
        var quoted = s.Trim();
        if (!(quoted.Length >= 2 && quoted[0] == '"' && quoted[^1] == '"')) quoted = "\"" + s + "\"";
        try { return JsonSerializer.Deserialize<string>(quoted) ?? ""; }
        catch (JsonException) { throw new ToolException("That is not a valid JSON string."); }
    }
}

/// <summary>RFC 4648 Base32 (the alphabet TOTP secrets use).</summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(byte[] data, bool pad = true)
    {
        var sb = new StringBuilder((data.Length + 4) / 5 * 8);
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        if (pad) while (sb.Length % 8 != 0) sb.Append('=');
        return sb.ToString();
    }

    public static byte[] Decode(string s)
    {
        var clean = Regex.Replace(s.ToUpperInvariant(), @"[\s=-]", "");
        var output = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in clean)
        {
            var v = Alphabet.IndexOf(c);
            if (v < 0) throw new ToolException($"\"{c}\" is not a Base32 character.");
            buffer = (buffer << 5) | v;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }
        return [.. output];
    }
}

/// <summary>International Morse code. Letters are split by spaces, words by " / ".</summary>
public static class Morse
{
    private static readonly Dictionary<char, string> Table = new()
    {
        ['A'] = ".-", ['B'] = "-...", ['C'] = "-.-.", ['D'] = "-..", ['E'] = ".", ['F'] = "..-.", ['G'] = "--.", ['H'] = "....",
        ['I'] = "..", ['J'] = ".---", ['K'] = "-.-", ['L'] = ".-..", ['M'] = "--", ['N'] = "-.", ['O'] = "---", ['P'] = ".--.",
        ['Q'] = "--.-", ['R'] = ".-.", ['S'] = "...", ['T'] = "-", ['U'] = "..-", ['V'] = "...-", ['W'] = ".--", ['X'] = "-..-",
        ['Y'] = "-.--", ['Z'] = "--..", ['0'] = "-----", ['1'] = ".----", ['2'] = "..---", ['3'] = "...--", ['4'] = "....-",
        ['5'] = ".....", ['6'] = "-....", ['7'] = "--...", ['8'] = "---..", ['9'] = "----.", ['.'] = ".-.-.-", [','] = "--..--",
        ['?'] = "..--..", ['\''] = ".----.", ['!'] = "-.-.--", ['/'] = "-..-.", ['('] = "-.--.", [')'] = "-.--.-", ['&'] = ".-...",
        [':'] = "---...", [';'] = "-.-.-.", ['='] = "-...-", ['+'] = ".-.-.", ['-'] = "-....-", ['_'] = "..--.-", ['"'] = ".-..-.",
        ['$'] = "...-..-", ['@'] = ".--.-.",
    };

    private static readonly Dictionary<string, char> Reverse = Table.ToDictionary(kv => kv.Value, kv => kv.Key);

    public static string Encode(string s) => string.Join(" / ",
        s.ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
         .Select(word => string.Join(' ', word.Where(Table.ContainsKey).Select(c => Table[c]))));

    public static string Decode(string s)
    {
        var normalized = s.Replace('·', '.').Replace('•', '.').Replace('—', '-').Replace('–', '-').Replace('_', '-');
        return string.Join(' ', Regex.Split(normalized.Trim(), @"\s*/\s*|\s{3,}|\|")
            .Select(word => string.Concat(word.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(code => Reverse.TryGetValue(code, out var c) ? c : '?'))));
    }
}
