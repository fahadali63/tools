using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Tools.Core.Toolkit;

/// <summary>Random and placeholder generators. All randomness comes from the OS crypto generator.</summary>
public static class GeneratorTools
{
    public const string Category = "Generators";

    private static ToolParam Count(string def = "1", double max = 1000) => new("count", "How many", ParamType.Number, def, Min: 1, Max: max);

    public static IEnumerable<ITool> All()
    {
        yield return new GeneratorTool("uuid-generator", "UUID generator", Category,
            a => Lines(a.Int("count"), () => Uuid(a.Choice("version"), a.Bool("uppercase"), a.Bool("hyphens"))),
            Count(), new ToolParam("version", "Version", ParamType.Choice, "v4", ["v4", "v7"]),
            new ToolParam("uppercase", "Uppercase", ParamType.Bool, "false"),
            new ToolParam("hyphens", "Hyphens", ParamType.Bool, "true"));
        yield return new GeneratorTool("nanoid-generator", "Nano ID generator", Category,
            a => Lines(a.Int("count"), () => RandomFrom(a.Text("alphabet"), a.Int("size"))),
            Count(), new ToolParam("size", "Length", ParamType.Number, "21", Min: 2, Max: 256),
            new ToolParam("alphabet", "Alphabet", ParamType.Text, "_-0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ"));
        yield return new GeneratorTool("password-generator", "Password generator", Category,
            a => Lines(a.Int("count"), () => Password(a.Int("length"), a.Bool("upper"), a.Bool("lower"), a.Bool("digits"), a.Bool("symbols"), a.Bool("noLookalikes"))),
            Count(), new ToolParam("length", "Length", ParamType.Number, "20", Min: 4, Max: 1024),
            new ToolParam("upper", "A-Z", ParamType.Bool, "true"), new ToolParam("lower", "a-z", ParamType.Bool, "true"),
            new ToolParam("digits", "0-9", ParamType.Bool, "true"), new ToolParam("symbols", "Symbols", ParamType.Bool, "true"),
            new ToolParam("noLookalikes", "Skip look-alikes (0 O l 1 I)", ParamType.Bool, "false"));
        yield return new GeneratorTool("passphrase-generator", "Passphrase generator", Category,
            a => Lines(a.Int("count"), () => Passphrase(a.Int("words"), a.Text("separator", "-"), a.Bool("capitalize"), a.Bool("number"))),
            Count(), new ToolParam("words", "Words", ParamType.Number, "5", Min: 3, Max: 20),
            new ToolParam("separator", "Separator", ParamType.Text, "-"),
            new ToolParam("capitalize", "Capitalize", ParamType.Bool, "true"),
            new ToolParam("number", "Add a number", ParamType.Bool, "true"));
        yield return new GeneratorTool("random-string", "Random string", Category,
            a => Lines(a.Int("count"), () => RandomFrom(Charset(a.Choice("charset")), a.Int("length"))),
            Count(), new ToolParam("length", "Length", ParamType.Number, "16", Min: 1, Max: 4096),
            new ToolParam("charset", "Characters", ParamType.Choice, "alphanumeric", ["alphanumeric", "letters", "lowercase", "uppercase", "digits", "hex", "base58"]));
        yield return new GeneratorTool("random-hex", "Random hex", Category,
            a => Lines(a.Int("count"), () => Convert.ToHexString(RandomNumberGenerator.GetBytes(a.Int("bytes"))).ToLowerInvariant()),
            Count(), new ToolParam("bytes", "Bytes", ParamType.Number, "16", Min: 1, Max: 1024));
        yield return new GeneratorTool("random-base64", "Random Base64", Category,
            a => Lines(a.Int("count"), () => Convert.ToBase64String(RandomNumberGenerator.GetBytes(a.Int("bytes")))),
            Count(), new ToolParam("bytes", "Bytes", ParamType.Number, "32", Min: 1, Max: 1024));
        yield return new GeneratorTool("secret-generator", "Secret key generator", Category,
            a => Secret(a.Int("bytes"), a.Choice("format")),
            new ToolParam("bytes", "Bytes", ParamType.Number, "32", Min: 8, Max: 512),
            new ToolParam("format", "Format", ParamType.Choice, "base64url", ["base64url", "base64", "hex", "base32"]));
        yield return new GeneratorTool("pin-generator", "PIN generator", Category,
            a => Lines(a.Int("count"), () => RandomFrom("0123456789", a.Int("length"))),
            Count(), new ToolParam("length", "Digits", ParamType.Number, "4", Min: 3, Max: 32));
        yield return new GeneratorTool("random-number", "Random number", Category,
            a => RandomNumbers(a.Number("min"), a.Number("max"), a.Int("count"), a.Int("decimals"), a.Bool("unique")),
            new ToolParam("min", "Min", ParamType.Number, "1"), new ToolParam("max", "Max", ParamType.Number, "100"),
            Count(), new ToolParam("decimals", "Decimals", ParamType.Number, "0", Min: 0, Max: 10),
            new ToolParam("unique", "No repeats", ParamType.Bool, "false"));
        yield return new GeneratorTool("dice-roller", "Dice roller", Category, a => Dice(a.Text("dice")),
            new ToolParam("dice", "Dice (e.g. 2d6+1)", ParamType.Text, "1d6"));
        yield return new GeneratorTool("random-color", "Random color", Category,
            a => Lines(a.Int("count"), RandomColor), Count());
        yield return new TextTool("random-picker", "Random picker", Category,
            (s, a) => Pick(s, a.Int("count")), Count());
        yield return new GeneratorTool("lorem-ipsum", "Lorem ipsum", Category,
            a => Lorem.Make(a.Choice("unit"), a.Int("count"), a.Bool("classic")),
            Count("3", 500), new ToolParam("unit", "Unit", ParamType.Choice, "paragraphs", ["paragraphs", "sentences", "words"]),
            new ToolParam("classic", "Start with \"Lorem ipsum\"", ParamType.Bool, "true"));
    }

    private static string Lines(int count, Func<string> make) => string.Join("\n", Enumerable.Range(0, count).Select(_ => make()));

    public static string Uuid(string version, bool upper, bool hyphens)
    {
        var g = version == "v7" ? Guid.CreateVersion7() : Guid.NewGuid();
        var s = g.ToString(hyphens ? "D" : "N");
        return upper ? s.ToUpperInvariant() : s;
    }

    public static string RandomFrom(string alphabet, int length)
    {
        var chars = alphabet.Distinct().ToArray();
        if (chars.Length < 2) throw new ToolException("The alphabet needs at least two different characters.");
        return string.Create(length, chars, (span, a) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = a[RandomNumberGenerator.GetInt32(a.Length)];
        });
    }

    private static string Charset(string name) => name switch
    {
        "letters" => "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz",
        "lowercase" => "abcdefghijklmnopqrstuvwxyz",
        "uppercase" => "ABCDEFGHIJKLMNOPQRSTUVWXYZ",
        "digits" => "0123456789",
        "hex" => "0123456789abcdef",
        "base58" => "123456789ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz",
        _ => "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789",
    };

    /// <summary>A password with at least one character from each chosen set, shuffled.</summary>
    public static string Password(int length, bool upper, bool lower, bool digits, bool symbols, bool noLookalikes)
    {
        var sets = new List<string>();
        if (upper) sets.Add("ABCDEFGHIJKLMNOPQRSTUVWXYZ");
        if (lower) sets.Add("abcdefghijklmnopqrstuvwxyz");
        if (digits) sets.Add("0123456789");
        if (symbols) sets.Add("!@#$%^&*()-_=+[]{};:,.?/~");
        if (sets.Count == 0) throw new ToolException("Pick at least one kind of character.");
        if (noLookalikes) sets = sets.Select(s => new string(s.Where(c => !"0O1lI|".Contains(c)).ToArray())).ToList();
        if (length < sets.Count) throw new ToolException($"Length must be at least {sets.Count} for these options.");
        var all = string.Concat(sets);
        var chars = sets.Select(s => s[RandomNumberGenerator.GetInt32(s.Length)])
            .Concat(Enumerable.Range(0, length - sets.Count).Select(_ => all[RandomNumberGenerator.GetInt32(all.Length)]))
            .ToArray();
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }

    public static string Passphrase(int words, string separator, bool capitalize, bool number)
    {
        var picked = Enumerable.Range(0, words).Select(_ => WordList.Words[RandomNumberGenerator.GetInt32(WordList.Words.Length)])
            .Select(w => capitalize ? char.ToUpperInvariant(w[0]) + w[1..] : w).ToList();
        if (number) picked[RandomNumberGenerator.GetInt32(picked.Count)] += RandomNumberGenerator.GetInt32(10).ToString(CultureInfo.InvariantCulture);
        return string.Join(separator, picked);
    }

    private static string Secret(int bytes, string format)
    {
        var data = RandomNumberGenerator.GetBytes(bytes);
        return format switch
        {
            "hex" => Convert.ToHexString(data).ToLowerInvariant(),
            "base64" => Convert.ToBase64String(data),
            "base32" => Base32.Encode(data, pad: false),
            _ => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_'),
        };
    }

    public static string RandomNumbers(double min, double max, int count, int decimals, bool unique)
    {
        if (max < min) (min, max) = (max, min);
        var scale = Math.Pow(10, decimals);
        var lo = (long)Math.Ceiling(min * scale);
        var hi = (long)Math.Floor(max * scale);
        if (hi < lo) throw new ToolException("There is no number in that range at this precision.");
        var span = hi - lo + 1;
        if (unique && count > span) throw new ToolException($"Only {span} different numbers fit in that range.");
        var seen = new HashSet<long>();
        var result = new List<string>();
        while (result.Count < count)
        {
            var v = lo + RandomLong(span);
            if (unique && !seen.Add(v)) continue;
            result.Add((v / scale).ToString("F" + decimals, CultureInfo.InvariantCulture));
        }
        return string.Join("\n", result);
    }

    private static long RandomLong(long exclusiveMax)
    {
        if (exclusiveMax <= int.MaxValue) return RandomNumberGenerator.GetInt32((int)exclusiveMax);
        Span<byte> buffer = stackalloc byte[8];
        var limit = ulong.MaxValue - ulong.MaxValue % (ulong)exclusiveMax;
        ulong r;
        do { RandomNumberGenerator.Fill(buffer); r = BitConverter.ToUInt64(buffer); } while (r >= limit);
        return (long)(r % (ulong)exclusiveMax);
    }

    public static string Dice(string notation)
    {
        var m = Regex.Match(notation.Replace(" ", ""), @"^(\d*)d(\d+)([+-]\d+)?$", RegexOptions.IgnoreCase);
        if (!m.Success) throw new ToolException("Write dice like 2d6, d20 or 3d8+2.");
        var count = m.Groups[1].Value.Length == 0 ? 1 : int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var sides = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var bonus = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        if (count is < 1 or > 1000 || sides is < 2 or > 1_000_000) throw new ToolException("Use 1 to 1000 dice with 2 or more sides.");
        var rolls = Enumerable.Range(0, count).Select(_ => RandomNumberGenerator.GetInt32(sides) + 1).ToList();
        var total = rolls.Sum() + bonus;
        return $"Total: {total}\nRolls: {string.Join(", ", rolls)}" + (bonus != 0 ? $"\nModifier: {bonus:+0;-0}" : "");
    }

    private static string RandomColor()
    {
        var b = RandomNumberGenerator.GetBytes(3);
        var (h, s, l) = Colors.ToHsl(b[0], b[1], b[2]);
        return $"#{b[0]:X2}{b[1]:X2}{b[2]:X2}  rgb({b[0]}, {b[1]}, {b[2]})  hsl({h:0}, {s:0}%, {l:0}%)";
    }

    private static string Pick(string s, int count)
    {
        var items = TextTools.SplitLines(s).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        if (items.Length == 0) throw new ToolException("Add some lines to pick from.");
        RandomNumberGenerator.Shuffle(items.AsSpan());
        return string.Join("\n", items.Take(Math.Min(count, items.Length)));
    }
}

/// <summary>Color math shared by the generators and the color tools.</summary>
public static class Colors
{
    public static (double H, double S, double L) ToHsl(byte r, byte g, byte b)
    {
        double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
        var max = Math.Max(rf, Math.Max(gf, bf));
        var min = Math.Min(rf, Math.Min(gf, bf));
        var l = (max + min) / 2;
        if (max == min) return (0, 0, l * 100);
        var d = max - min;
        var s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
        double h = max == rf ? (gf - bf) / d + (gf < bf ? 6 : 0) : max == gf ? (bf - rf) / d + 2 : (rf - gf) / d + 4;
        return (h * 60, s * 100, l * 100);
    }
}

public static class Lorem
{
    private static readonly string[] Words =
        ("lorem ipsum dolor sit amet consectetur adipiscing elit sed do eiusmod tempor incididunt ut labore et dolore magna aliqua " +
         "enim ad minim veniam quis nostrud exercitation ullamco laboris nisi aliquip ex ea commodo consequat duis aute irure in " +
         "reprehenderit voluptate velit esse cillum fugiat nulla pariatur excepteur sint occaecat cupidatat non proident sunt culpa qui " +
         "officia deserunt mollit anim id est laborum curabitur pretium tincidunt lacus nunc pulvinar sapien ligula viverra vitae " +
         "congue eu consequat ac felis donec et odio pellentesque diam volutpat commodo amet massa tempor nec feugiat nisl pretium " +
         "fusce placerat orci nulla facilisi morbi tempus iaculis urna neque aliquam vestibulum mattis ullamcorper velit").Split(' ');

    private const string Classic = "Lorem ipsum dolor sit amet, consectetur adipiscing elit";

    public static string Make(string unit, int count, bool classic)
    {
        return unit switch
        {
            "words" => string.Join(' ', Enumerable.Range(0, count).Select(i => classic && i < 5 ? Classic.Split(' ')[i].TrimEnd(',').ToLowerInvariant() : Word())),
            "sentences" => string.Join(' ', Enumerable.Range(0, count).Select(i => i == 0 && classic ? Classic + "." : Sentence())),
            _ => string.Join("\n\n", Enumerable.Range(0, count).Select(i =>
                string.Join(' ', Enumerable.Range(0, 4 + RandomNumberGenerator.GetInt32(4)).Select(j => i == 0 && j == 0 && classic ? Classic + "." : Sentence())))),
        };
    }

    private static string Word() => Words[RandomNumberGenerator.GetInt32(Words.Length)];

    private static string Sentence()
    {
        var n = 6 + RandomNumberGenerator.GetInt32(10);
        var words = Enumerable.Range(0, n).Select(_ => Word()).ToList();
        if (n > 9) words[RandomNumberGenerator.GetInt32(3, n - 3)] += ",";
        var s = string.Join(' ', words);
        return char.ToUpperInvariant(s[0]) + s[1..] + ".";
    }
}

/// <summary>Short, common, easy-to-type words for passphrases. 352 words, so each adds about 8.5 bits.</summary>
internal static class WordList
{
    public static readonly string[] Words = (
        "able acid aged also apple arch arm army atom aunt away baby back bake ball band bank barn base bath beach bean bear beef bell belt " +
        "bench bike bird blue boat body bold bone book boot born boss bowl brain brave bread brick bride brush bulb bush busy cable cake " +
        "calm camp card care cart case cash cave chain chair chalk cheek chef chess chin city clay clip clock cloud club coal coat code coin " +
        "cold cook copy coral corn cost cozy crab crew crop crow cube cup curl cute daisy dance dark dawn deck deer desk dial dice diet dish " +
        "dock doll door dose dove draw dream dress drum duck dune dust eagle earth easy echo edge egg elbow elk empty end epic even exit fact " +
        "fair farm fast fern field film fire fish five flag flat flute foam fog folk food fork fox frog fuel game gate gear gift glad glow " +
        "goat gold golf good grape grass green grid gull hair half hall hand happy harp hat hawk heat hero hill hint hive home honey hook " +
        "horn horse hotel hunt icon idea inch iron ivy jade jam jar jazz jeans jelly jet job joke juice jump jury kayak keen kettle key kid " +
        "kind king kite kiwi knee knot lab lake lamp land lane lark lava lawn leaf lemon lens lily lime lion list loaf lock loft loud lucky " +
        "lunar lunch magic maple map march mask meal melon mesh mild milk mint mist moon moss moth mule music nest net night noble noon north " +
        "note oak oasis ocean olive onion opal orbit otter oval owl page paint palm panda paper park pearl pen pepper piano pilot pine pizza " +
        "plum polar pond pony pool pride prize puma quiet quilt rabbit radio rain ramp raven reef rice ring river road robin rock roof rose " +
        "ruby rug sail salt sand scarf seal seed shell ship shoe silk sky snow sofa solar song spoon star stone storm sugar sun swan table " +
        "tea tent tiger toast tower train tree tulip twig unit urban vase velvet violet wagon wave wheel whale wind wolf wool yard yarn zebra").Split(' ');
}
