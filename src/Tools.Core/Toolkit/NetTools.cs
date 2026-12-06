using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace Tools.Core.Toolkit;

/// <summary>IP addresses and subnets, URLs and query strings, HTTP status codes, MIME types, user agents. All offline.</summary>
public static partial class NetTools
{
    public const string Category = "Network and web";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------- IPv4 ----------

    public static uint ParseIPv4(string text)
    {
        var t = text.Trim();
        if (uint.TryParse(t, NumberStyles.None, Inv, out var n) && !t.Contains('.')) return n;
        if (IPAddress.TryParse(t, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork && t.Count(c => c == '.') == 3)
        {
            var b = ip.GetAddressBytes();
            return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
        }
        throw new ToolException($"\"{text}\" is not an IPv4 address.");
    }

    public static string IPv4(uint v) => $"{v >> 24}.{(v >> 16) & 255}.{(v >> 8) & 255}.{v & 255}";

    public static (uint Network, int Prefix) ParseCidr(string text)
    {
        var parts = text.Trim().Split('/');
        var ip = ParseIPv4(parts[0]);
        int prefix;
        if (parts.Length == 1) prefix = 32;
        else if (int.TryParse(parts[1], NumberStyles.None, Inv, out var p) && p <= 32) prefix = p;
        else if (parts[1].Contains('.')) prefix = PrefixOfMask(ParseIPv4(parts[1]));
        else throw new ToolException($"\"/{parts[1]}\" is not a prefix length (0 to 32).");
        return (ip & Mask(prefix), prefix);
    }

    public static uint Mask(int prefix) => prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);

    private static int PrefixOfMask(uint mask)
    {
        var prefix = BitOperations.PopCount(mask);
        if (Mask(prefix) != mask) throw new ToolException("That subnet mask is not valid (the 1 bits must come first).");
        return prefix;
    }

    public static string Subnet(string cidr)
    {
        var host = ParseIPv4(cidr.Split('/')[0]);
        var (net, prefix) = ParseCidr(cidr);
        var mask = Mask(prefix);
        var broadcast = net | ~mask;
        var size = 1UL << (32 - prefix);
        var (first, last, usable) = prefix switch
        {
            32 => (net, net, 1UL),
            31 => (net, broadcast, 2UL),
            _ => (net + 1, broadcast - 1, size - 2),
        };
        var firstOctet = net >> 24;
        var cls = firstOctet switch { < 128 => "A", < 192 => "B", < 224 => "C", < 240 => "D (multicast)", _ => "E (reserved)" };
        return Fmt.Report(("Address", IPv4(host)), ("Network", $"{IPv4(net)}/{prefix}"), ("Subnet mask", IPv4(mask)), ("Wildcard mask", IPv4(~mask)),
            ("Broadcast", prefix >= 31 ? "none" : IPv4(broadcast)), ("First host", IPv4(first)), ("Last host", IPv4(last)),
            ("Usable hosts", usable.ToString("#,0", Inv)), ("Total addresses", size.ToString("#,0", Inv)), ("Class", cls),
            ("Type", Kind(host)), ("Binary mask", string.Join(".", Enumerable.Range(0, 4).Select(i => System.Convert.ToString((int)((mask >> (24 - 8 * i)) & 255), 2).PadLeft(8, '0')))));
    }

    private static string Kind(uint ip) => ip switch
    {
        _ when (ip >> 24) == 10 || (ip >> 20) == (172 << 4 | 1) || (ip >> 16) == (192 << 8 | 168) => "private",
        _ when (ip >> 24) == 127 => "loopback",
        _ when (ip >> 16) == (169 << 8 | 254) => "link-local",
        _ when (ip >> 22) == (100 << 2 | 1) => "carrier-grade NAT (shared)",
        _ when (ip >> 28) == 14 => "multicast",
        _ => "public",
    };

    public static List<string> Split(string cidr, int newPrefix)
    {
        var (net, prefix) = ParseCidr(cidr);
        if (newPrefix < prefix || newPrefix > 32) throw new ToolException($"The new prefix must be between /{prefix} and /32.");
        var count = 1UL << (newPrefix - prefix);
        if (count > 65536) throw new ToolException($"That makes {count:#,0} subnets. Pick a shorter prefix (at most 65,536 subnets).");
        var step = 1UL << (32 - newPrefix);
        return Enumerable.Range(0, (int)count).Select(i => $"{IPv4((uint)(net + (ulong)i * step))}/{newPrefix}").ToList();
    }

    /// <summary>The fewest CIDR blocks that exactly cover start..end.</summary>
    public static List<string> RangeToCidrs(uint start, uint end)
    {
        if (end < start) (start, end) = (end, start);
        var result = new List<string>();
        ulong s = start, e = end;
        while (s <= e)
        {
            var size = s == 0 ? 32 : BitOperations.TrailingZeroCount((uint)s);
            while (size > 0 && s + (1UL << size) - 1 > e) size--;
            result.Add($"{IPv4((uint)s)}/{32 - size}");
            s += 1UL << size;
        }
        return result;
    }

    // ---------- IPv6 ----------

    public static string IPv6Report(string text)
    {
        var parts = text.Trim().Split('/');
        if (!IPAddress.TryParse(parts[0], out var ip) || ip.AddressFamily != AddressFamily.InterNetworkV6) throw new ToolException($"\"{parts[0]}\" is not an IPv6 address.");
        var prefix = parts.Length > 1 && int.TryParse(parts[1], NumberStyles.None, Inv, out var p) && p <= 128 ? p : parts.Length > 1 ? throw new ToolException("The prefix must be 0 to 128.") : 128;
        var bytes = ip.GetAddressBytes();
        var value = new BigInteger(bytes, isUnsigned: true, isBigEndian: true);
        var mask = prefix == 0 ? BigInteger.Zero : ((BigInteger.One << prefix) - 1) << (128 - prefix);
        var net = value & mask;
        var last = net | (((BigInteger.One << 128) - 1) ^ mask);
        static string Full(BigInteger v) => string.Join(":", Enumerable.Range(0, 8).Select(i => ((int)((v >> (112 - 16 * i)) & 0xFFFF)).ToString("x4", CultureInfo.InvariantCulture)));
        static string Short(BigInteger v) => IPAddress.Parse(Full(v)).ToString();
        return Fmt.Report(("Compressed", Short(value)), ("Expanded", Full(value)), ("Network", $"{Short(net)}/{prefix}"), ("First address", Short(net)),
            ("Last address", Short(last)), ("Addresses", prefix >= 64 ? (BigInteger.One << (128 - prefix)).ToString("#,0", Inv) : $"2^{128 - prefix}"),
            ("Type", Short(value) switch
            {
                "::1" => "loopback",
                var s when s.StartsWith("fe8", StringComparison.Ordinal) || s.StartsWith("fe9", StringComparison.Ordinal) || s.StartsWith("fea", StringComparison.Ordinal) || s.StartsWith("feb", StringComparison.Ordinal) => "link-local",
                var s when s.StartsWith("fc", StringComparison.Ordinal) || s.StartsWith("fd", StringComparison.Ordinal) => "unique local (private)",
                var s when s.StartsWith("ff", StringComparison.Ordinal) => "multicast",
                var s when s.StartsWith("2001:db8", StringComparison.Ordinal) => "documentation",
                _ => "global unicast",
            }),
            ("Reverse DNS", string.Join(".", Full(value).Replace(":", "").Reverse()) + ".ip6.arpa"));
    }

    // ---------- URLs ----------

    public static Uri Url(string text)
    {
        var t = text.Trim();
        if (!t.Contains("://", StringComparison.Ordinal)) t = "https://" + t;
        return Uri.TryCreate(t, UriKind.Absolute, out var u) ? u : throw new ToolException($"\"{text}\" is not a web address.");
    }

    public static List<(string Key, string Value)> Query(string query) =>
        query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => { var i = p.IndexOf('='); return i < 0 ? (Decode(p), "") : (Decode(p[..i]), Decode(p[(i + 1)..])); }).ToList();

    private static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));

    public static string BuildQuery(IEnumerable<(string Key, string Value)> pairs) =>
        string.Join("&", pairs.Select(p => Uri.EscapeDataString(p.Key) + (p.Value.Length > 0 ? "=" + Uri.EscapeDataString(p.Value) : "")));

    private static readonly string[] TrackingPrefixes = ["utm_", "mc_", "pk_", "hsa_", "_hs", "vero_", "oly_", "__s"];
    private static readonly HashSet<string> TrackingKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "fbclid", "gclid", "gclsrc", "dclid", "gbraid", "wbraid", "msclkid", "yclid", "twclid", "ttclid", "li_fat_id", "igshid", "mkt_tok",
        "_ga", "_gl", "ref_src", "ref_url", "si", "spm", "scm", "s_cid", "trk", "trkCampaign", "ncid", "cmpid", "ocid", "sr_share",
    };

    public static bool IsTracking(string key) =>
        TrackingKeys.Contains(key) || TrackingPrefixes.Any(p => key.StartsWith(p, StringComparison.OrdinalIgnoreCase));

    public static string Clean(string url, bool utmOnly)
    {
        var u = Url(url);
        var kept = Query(u.Query).Where(p => utmOnly ? !p.Key.StartsWith("utm_", StringComparison.OrdinalIgnoreCase) : !IsTracking(p.Key)).ToList();
        var b = new UriBuilder(u) { Query = BuildQuery(kept) };
        return b.Uri.GetComponents(UriComponents.AbsoluteUri, UriFormat.UriEscaped);
    }

    // ---------- user agents ----------

    public static string UserAgent(string ua)
    {
        string Find(string pattern) => Regex.Match(ua, pattern, RegexOptions.IgnoreCase) is { Success: true } m ? m.Groups[1].Value.Replace('_', '.') : "";
        var browser =
            Find(@"Edg(?:e|A|iOS)?/([\d.]+)") is { Length: > 0 } edge ? $"Microsoft Edge {edge}" :
            Find(@"OPR/([\d.]+)") is { Length: > 0 } opera ? $"Opera {opera}" :
            Find(@"SamsungBrowser/([\d.]+)") is { Length: > 0 } samsung ? $"Samsung Internet {samsung}" :
            Find(@"Firefox/([\d.]+)") is { Length: > 0 } ff ? $"Firefox {ff}" :
            Find(@"FxiOS/([\d.]+)") is { Length: > 0 } ffi ? $"Firefox (iOS) {ffi}" :
            Find(@"CriOS/([\d.]+)") is { Length: > 0 } crios ? $"Chrome (iOS) {crios}" :
            Find(@"Chrome/([\d.]+)") is { Length: > 0 } chrome ? $"Chrome {chrome}" :
            Find(@"Version/([\d.]+).*Safari") is { Length: > 0 } safari ? $"Safari {safari}" :
            Find(@"(?:bot|crawler|spider)") is var _ && Regex.IsMatch(ua, "bot|crawler|spider|curl|wget|python", RegexOptions.IgnoreCase) ? "Bot or script" : "Unknown";
        var os =
            Find(@"Windows NT ([\d.]+)") is { Length: > 0 } nt ? "Windows " + (nt switch { "10.0" => "10 or 11", "6.3" => "8.1", "6.2" => "8", "6.1" => "7", _ => nt }) :
            Find(@"Android ([\d.]+)") is { Length: > 0 } android ? $"Android {android}" :
            Find(@"(?:iPhone|CPU) OS ([\d_]+)") is { Length: > 0 } ios ? $"iOS {ios}" :
            Find(@"Mac OS X ([\d_.]+)") is { Length: > 0 } mac ? $"macOS {mac}" :
            ua.Contains("CrOS", StringComparison.Ordinal) ? "ChromeOS" :
            ua.Contains("Linux", StringComparison.Ordinal) ? "Linux" : "Unknown";
        var device = Regex.IsMatch(ua, "iPad|Tablet", RegexOptions.IgnoreCase) || (ua.Contains("Android", StringComparison.Ordinal) && !ua.Contains("Mobile", StringComparison.Ordinal)) ? "tablet"
            : Regex.IsMatch(ua, "Mobi|iPhone|Android", RegexOptions.IgnoreCase) ? "phone" : browser == "Bot or script" ? "bot" : "desktop";
        var engine = ua.Contains("Gecko/", StringComparison.Ordinal) && ua.Contains("Firefox", StringComparison.Ordinal) ? "Gecko"
            : ua.Contains("AppleWebKit", StringComparison.Ordinal) && (ua.Contains("Chrome", StringComparison.Ordinal) || ua.Contains("Edg", StringComparison.Ordinal)) ? "Blink"
            : ua.Contains("AppleWebKit", StringComparison.Ordinal) ? "WebKit" : "unknown";
        return Fmt.Report(("Browser", browser), ("Engine", engine), ("Operating system", os), ("Device", device));
    }

    // ---------- reference tables ----------

    public static readonly Dictionary<int, (string Name, string Meaning)> Statuses = new()
    {
        [100] = ("Continue", "Keep sending the request body."), [101] = ("Switching Protocols", "The server is switching protocol, e.g. to WebSocket."),
        [200] = ("OK", "It worked."), [201] = ("Created", "A new resource was made."), [202] = ("Accepted", "Taken in; will be processed later."),
        [204] = ("No Content", "It worked; nothing to send back."), [206] = ("Partial Content", "Part of the file, for a Range request."),
        [301] = ("Moved Permanently", "The address changed for good; update links."), [302] = ("Found", "Temporarily somewhere else."),
        [303] = ("See Other", "Get the result from another address."), [304] = ("Not Modified", "Your cached copy is still good."),
        [307] = ("Temporary Redirect", "Temporarily elsewhere; repeat the same method."), [308] = ("Permanent Redirect", "Moved for good; repeat the same method."),
        [400] = ("Bad Request", "The request is malformed."), [401] = ("Unauthorized", "Sign-in needed or the credentials are wrong."),
        [402] = ("Payment Required", "Payment needed."), [403] = ("Forbidden", "Signed in, but not allowed."), [404] = ("Not Found", "Nothing at this address."),
        [405] = ("Method Not Allowed", "This address doesn't accept that method."), [406] = ("Not Acceptable", "Can't answer in the format asked for."),
        [408] = ("Request Timeout", "The request took too long to arrive."), [409] = ("Conflict", "Clashes with the current state, e.g. an edit conflict."),
        [410] = ("Gone", "Removed for good."), [411] = ("Length Required", "Content-Length header needed."), [412] = ("Precondition Failed", "An If-* condition failed."),
        [413] = ("Content Too Large", "The upload is too big."), [414] = ("URI Too Long", "The address is too long."), [415] = ("Unsupported Media Type", "The body's format is not accepted."),
        [416] = ("Range Not Satisfiable", "The requested range is outside the file."), [418] = ("I'm a teapot", "An April Fools' joke code."),
        [422] = ("Unprocessable Content", "Well formed, but the data is invalid."), [425] = ("Too Early", "Might be a replay; try later."),
        [426] = ("Upgrade Required", "Switch protocol first."), [428] = ("Precondition Required", "Send a conditional request."),
        [429] = ("Too Many Requests", "Rate limited; slow down (see Retry-After)."), [431] = ("Request Header Fields Too Large", "Headers are too big."),
        [451] = ("Unavailable For Legal Reasons", "Blocked for legal reasons."),
        [500] = ("Internal Server Error", "The server failed."), [501] = ("Not Implemented", "The server can't do this."),
        [502] = ("Bad Gateway", "A server behind this one gave a bad answer."), [503] = ("Service Unavailable", "Down or overloaded; try later."),
        [504] = ("Gateway Timeout", "A server behind this one didn't answer in time."), [505] = ("HTTP Version Not Supported", "Wrong HTTP version."),
        [507] = ("Insufficient Storage", "The server is out of space."), [508] = ("Loop Detected", "Infinite loop while processing."),
        [511] = ("Network Authentication Required", "Sign in to the network (e.g. hotel Wi-Fi)."),
    };

    public static readonly Dictionary<string, string> Mime = new(StringComparer.OrdinalIgnoreCase)
    {
        ["html"] = "text/html", ["htm"] = "text/html", ["css"] = "text/css", ["js"] = "text/javascript", ["mjs"] = "text/javascript", ["json"] = "application/json",
        ["xml"] = "application/xml", ["txt"] = "text/plain", ["csv"] = "text/csv", ["tsv"] = "text/tab-separated-values", ["md"] = "text/markdown",
        ["yaml"] = "application/yaml", ["yml"] = "application/yaml", ["ics"] = "text/calendar", ["vcf"] = "text/vcard",
        ["png"] = "image/png", ["jpg"] = "image/jpeg", ["jpeg"] = "image/jpeg", ["gif"] = "image/gif", ["webp"] = "image/webp", ["avif"] = "image/avif",
        ["svg"] = "image/svg+xml", ["ico"] = "image/vnd.microsoft.icon", ["bmp"] = "image/bmp", ["tif"] = "image/tiff", ["tiff"] = "image/tiff", ["heic"] = "image/heic",
        ["mp3"] = "audio/mpeg", ["wav"] = "audio/wav", ["ogg"] = "audio/ogg", ["opus"] = "audio/opus", ["flac"] = "audio/flac", ["m4a"] = "audio/mp4", ["aac"] = "audio/aac",
        ["mp4"] = "video/mp4", ["webm"] = "video/webm", ["mkv"] = "video/x-matroska", ["mov"] = "video/quicktime", ["avi"] = "video/x-msvideo",
        ["pdf"] = "application/pdf", ["zip"] = "application/zip", ["gz"] = "application/gzip", ["tar"] = "application/x-tar", ["7z"] = "application/x-7z-compressed",
        ["rar"] = "application/vnd.rar", ["doc"] = "application/msword", ["docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ["xls"] = "application/vnd.ms-excel", ["xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ["ppt"] = "application/vnd.ms-powerpoint", ["pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ["odt"] = "application/vnd.oasis.opendocument.text", ["ods"] = "application/vnd.oasis.opendocument.spreadsheet", ["rtf"] = "application/rtf",
        ["epub"] = "application/epub+zip", ["woff"] = "font/woff", ["woff2"] = "font/woff2", ["ttf"] = "font/ttf", ["otf"] = "font/otf",
        ["wasm"] = "application/wasm", ["exe"] = "application/vnd.microsoft.portable-executable", ["apk"] = "application/vnd.android.package-archive",
        ["bin"] = "application/octet-stream", ["sql"] = "application/sql", ["webmanifest"] = "application/manifest+json",
    };

    // ---------- chmod ----------

    public static string Chmod(string text)
    {
        var t = text.Trim();
        int mode;
        if (Regex.IsMatch(t, "^[0-7]{3,4}$")) mode = System.Convert.ToInt32(t, 8);
        else
        {
            var sym = t.Length == 10 ? t[1..] : t;
            if (!Regex.IsMatch(sym, "^([r-][w-][xsS-]){2}[r-][w-][xtT-]$")) throw new ToolException("Type a number like 755 or letters like rwxr-xr-x.");
            mode = 0;
            for (var i = 0; i < 9; i++)
                if (sym[i] is not '-' and not 'S' and not 'T') mode |= 1 << (8 - i);
            if (sym[2] is 's' or 'S') mode |= 0x800;
            if (sym[5] is 's' or 'S') mode |= 0x400;
            if (sym[8] is 't' or 'T') mode |= 0x200;
        }
        var chars = new StringBuilder();
        for (var i = 0; i < 9; i++) chars.Append((mode & (1 << (8 - i))) != 0 ? "rwx"[i % 3] : '-');
        if ((mode & 0x800) != 0) chars[2] = chars[2] == 'x' ? 's' : 'S';
        if ((mode & 0x400) != 0) chars[5] = chars[5] == 'x' ? 's' : 'S';
        if ((mode & 0x200) != 0) chars[8] = chars[8] == 'x' ? 't' : 'T';
        string Who(int shift) { var bits = (mode >> shift) & 7; var can = new List<string>(); if ((bits & 4) != 0) can.Add("read"); if ((bits & 2) != 0) can.Add("write"); if ((bits & 1) != 0) can.Add("run"); return can.Count == 0 ? "nothing" : string.Join(", ", can); }
        var octal = System.Convert.ToString(mode, 8);
        return Fmt.Report(("Number", octal.Length < 3 ? octal.PadLeft(3, '0') : octal), ("Letters", chars.ToString()), ("Owner can", Who(6)), ("Group can", Who(3)),
            ("Others can", Who(0)), ("Command", $"chmod {(octal.Length < 3 ? octal.PadLeft(3, '0') : octal)} file"));
    }

    // ---------- tools ----------

    public static IEnumerable<ITool> All()
    {
        yield return new TextTool("ip-converter", "IP address converter", Category, (t, _) =>
        {
            var v = ParseIPv4(t);
            return Fmt.Report(("Dotted", IPv4(v)), ("Decimal", v.ToString(Inv)), ("Hex", "0x" + v.ToString("X8", Inv)),
                ("Binary", string.Join(".", Enumerable.Range(0, 4).Select(i => System.Convert.ToString((int)((v >> (24 - 8 * i)) & 255), 2).PadLeft(8, '0')))),
                ("IPv6 mapped", "::ffff:" + IPv4(v)), ("Type", Kind(v)));
        });
        yield return new TextTool("subnet-calculator", "Subnet calculator", Category, (t, _) => Subnet(t.Trim().Length == 0 ? "192.168.1.10/24" : t));
        yield return new TextTool("cidr-splitter", "Split a CIDR block", Category, (t, a) => string.Join("\n", Split(t, a.Int("prefix"))),
            new ToolParam("prefix", "Split into /", ParamType.Number, "26", Min: 0, Max: 32));
        yield return new GeneratorTool("ip-range-to-cidr", "IP range to CIDR", Category, a =>
            string.Join("\n", RangeToCidrs(ParseIPv4(a.Text("start")), ParseIPv4(a.Text("end")))),
            new ToolParam("start", "First address", ParamType.Text, "192.168.0.10"), new ToolParam("end", "Last address", ParamType.Text, "192.168.0.100"));
        yield return new TextTool("ipv6-calculator", "IPv6 calculator", Category, (t, _) => IPv6Report(t.Trim().Length == 0 ? "2001:db8::1/64" : t));

        yield return new TextTool("url-parser", "URL parser", Category, (t, _) =>
        {
            var u = Url(t);
            var rows = new List<(string, string)> { ("Scheme", u.Scheme), ("Host", u.Host), ("Port", u.Port.ToString(Inv) + (u.IsDefaultPort ? " (default)" : "")),
                ("Path", Uri.UnescapeDataString(u.AbsolutePath)), ("Fragment", u.Fragment.TrimStart('#')) };
            if (u.UserInfo.Length > 0) rows.Insert(1, ("User", u.UserInfo));
            rows.AddRange(Query(u.Query).Select(p => ($"Query {p.Key}", p.Value)));
            return Fmt.Report([.. rows]);
        });
        yield return new TextTool("url-cleaner", "Remove tracking from links", Category, (t, _) =>
            string.Join("\n", TextTools.SplitLines(t).Select(l => l.Trim().Length == 0 ? l : Clean(l, utmOnly: false))));
        yield return new TextTool("utm-cleaner", "Remove UTM tags", Category, (t, _) =>
            string.Join("\n", TextTools.SplitLines(t).Select(l => l.Trim().Length == 0 ? l : Clean(l, utmOnly: true))));
        yield return new TextTool("query-string-parser", "Query string parser", Category, (t, _) =>
        {
            var q = t.Contains('?') ? t[(t.IndexOf('?') + 1)..] : t;
            var hash = q.IndexOf('#');
            if (hash >= 0) q = q[..hash];
            return Fmt.Report([.. Query(q.Trim())]);
        });
        yield return new TextTool("query-string-builder", "Query string builder", Category, (t, a) =>
        {
            var pairs = TextTools.SplitLines(t).Where(l => l.Trim().Length > 0).Select(l =>
            {
                var i = l.IndexOfAny(['=', ':']);
                return i < 0 ? (l.Trim(), "") : (l[..i].Trim(), l[(i + 1)..].Trim());
            });
            var q = BuildQuery(pairs);
            var b = a.Text("base").Trim();
            return b.Length == 0 ? "?" + q : b + (b.Contains('?') ? "&" : "?") + q;
        }, new ToolParam("base", "Address (optional)", ParamType.Text, "https://example.com/search"));
        yield return new GeneratorTool("utm-builder", "UTM link builder", Category, a =>
        {
            var u = Url(a.Text("url"));
            if (a.Text("source").Trim().Length == 0) throw new ToolException("utm_source is required (e.g. newsletter, facebook).");
            var pairs = Query(u.Query).Where(p => !p.Key.StartsWith("utm_", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var k in new[] { "source", "medium", "campaign", "term", "content" })
                if (a.Text(k).Trim() is { Length: > 0 } v) pairs.Add(($"utm_{k}", v));
            return new UriBuilder(u) { Query = BuildQuery(pairs) }.Uri.AbsoluteUri;
        }, new ToolParam("url", "Link", ParamType.Text, "https://example.com/pricing"), new ToolParam("source", "Source", ParamType.Text, "newsletter"),
           new ToolParam("medium", "Medium", ParamType.Text, "email"), new ToolParam("campaign", "Campaign", ParamType.Text, "launch"),
           new ToolParam("term", "Term"), new ToolParam("content", "Content"));
        yield return new TextTool("github-url-parser", "GitHub link parser", Category, (t, _) =>
        {
            var u = Url(t);
            var p = u.AbsolutePath.Trim('/').Split('/');
            if (!u.Host.EndsWith("github.com", StringComparison.OrdinalIgnoreCase) || p.Length < 2) throw new ToolException("That is not a GitHub repository link.");
            var repo = p[1].EndsWith(".git", StringComparison.Ordinal) ? p[1][..^4] : p[1];
            var rows = new List<(string, string)> { ("Owner", p[0]), ("Repository", repo) };
            if (p.Length > 3 && p[2] is "tree" or "blob") { rows.Add(("Branch or tag", p[3])); if (p.Length > 4) rows.Add(("Path", string.Join("/", p[4..]))); }
            if (p.Length > 3 && p[2] is "pull" or "issues") rows.Add((p[2] == "pull" ? "Pull request" : "Issue", p[3]));
            rows.Add(("Clone (HTTPS)", $"https://github.com/{p[0]}/{repo}.git"));
            rows.Add(("Clone (SSH)", $"git@github.com:{p[0]}/{repo}.git"));
            if (p.Length > 4 && p[2] == "blob") rows.Add(("Raw file", $"https://raw.githubusercontent.com/{p[0]}/{repo}/{p[3]}/{string.Join("/", p[4..])}"));
            return Fmt.Report([.. rows]);
        });
        yield return new TextTool("user-agent", "User agent parser", Category, (t, _) =>
            t.Trim().Length == 0 ? throw new ToolException("Paste a user agent string.") : UserAgent(t.Trim()));
        yield return new TextTool("http-status", "HTTP status codes", Category, (t, _) =>
        {
            var q = t.Trim();
            if (q.Length == 0) return string.Join("\n", Statuses.Select(s => $"{s.Key} {s.Value.Name}"));
            if (int.TryParse(q, NumberStyles.None, Inv, out var code))
                return Statuses.TryGetValue(code, out var s) ? $"{code} {s.Name}\n{s.Meaning}"
                    : $"{code} is not a standard code. {(code / 100) switch { 1 => "1xx: information", 2 => "2xx: success", 3 => "3xx: redirect", 4 => "4xx: client error", 5 => "5xx: server error", _ => "Codes go from 100 to 599" }}.";
            var hits = Statuses.Where(s => s.Value.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || s.Value.Meaning.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            return hits.Count == 0 ? "No match." : string.Join("\n", hits.Select(s => $"{s.Key} {s.Value.Name}: {s.Value.Meaning}"));
        });
        yield return new TextTool("mime-lookup", "MIME type lookup", Category, (t, _) =>
        {
            var q = t.Trim().TrimStart('*').TrimStart('.');
            if (q.Length == 0) throw new ToolException("Type a file extension (pdf) or a MIME type (image/png).");
            if (q.Contains('/'))
            {
                var exts = Mime.Where(m => m.Value.Equals(q, StringComparison.OrdinalIgnoreCase)).Select(m => "." + m.Key).ToList();
                return exts.Count == 0 ? "No extension known for that type." : $"{q}: {string.Join(", ", exts)}";
            }
            return Mime.TryGetValue(q, out var type) ? $".{q.ToLowerInvariant()}: {type}" : $".{q}: not in the list (application/octet-stream is the safe default)";
        });
        yield return new TextTool("chmod-calculator", "chmod calculator", Category, (t, _) => Chmod(t.Trim().Length == 0 ? "755" : t));
    }
}
