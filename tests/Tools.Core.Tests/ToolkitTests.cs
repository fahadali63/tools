using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Tools.Core.Toolkit;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class ToolkitTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-kit").FullName;
    private readonly ToolCatalog _catalog = EngineRegistry.CreateTools();
    public void Dispose() => Directory.Delete(_dir, true);

    private async Task<string> Run(string id, string? text = null, params (string Key, string Value)[] values)
    {
        var result = await _catalog.Get(id).RunAsync(new ToolRequest(text, null, values.ToDictionary(v => v.Key, v => v.Value)));
        return result.Text!;
    }

    [Fact]
    public void Catalog_has_unique_ids_and_valid_params()
    {
        Assert.True(_catalog.All.Count > 100);
        foreach (var tool in _catalog.All)
        {
            Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", tool.Id);
            foreach (var p in tool.Params)
            {
                if (p.Type == ParamType.Choice)
                {
                    Assert.NotNull(p.Choices);
                    Assert.True(p.Default == null || p.Choices!.Contains(p.Default), $"{tool.Id}.{p.Name} default not in choices");
                }
            }
        }
        Assert.Contains(_catalog.Search("case snake"), t => t.Id == "snake-case");
    }

    [Theory]
    [InlineData("camel-case", "hello world-again", "helloWorldAgain")]
    [InlineData("pascal-case", "XMLHttpRequest value", "XmlHttpRequestValue")]
    [InlineData("snake-case", "helloWorld2Fast", "hello_world_2_fast")]
    [InlineData("constant-case", "max-retry count", "MAX_RETRY_COUNT")]
    [InlineData("kebab-case", "Some_Thing Else", "some-thing-else")]
    [InlineData("title-case", "the lord of the rings", "The Lord of the Rings")]
    [InlineData("sentence-case", "HELLO THERE. how ARE you?", "Hello there. How are you?")]
    public async Task Case_tools(string id, string input, string expected) => Assert.Equal(expected, await Run(id, input));

    [Fact]
    public void Stats_count_words_sentences_and_paragraphs()
    {
        var s = TextTools.Stats("Hello world. It's me!\n\nSecond para here");
        Assert.Equal(7, s.Words);
        Assert.Equal(3, s.Sentences);
        Assert.Equal(2, s.Paragraphs);
        Assert.Equal(3, s.Lines);
    }

    [Fact]
    public async Task Line_tools()
    {
        Assert.Equal("file1\nfile2\nfile10", await Run("sort-lines", "file10\nfile2\nfile1", ("order", "natural")));
        Assert.Equal("a\nB", await Run("remove-duplicate-lines", "a\nB\nA\nb", ("ignoreCase", "true")));
        Assert.Equal("a\nb", await Run("remove-empty-lines", "a\n\n  \nb"));
        Assert.Equal(" 9. x\n10. y", await Run("line-numbers", "x\ny", ("start", "9")));
        Assert.Equal("one two three", await Run("line-break-formatter", "one\n two\nthree"));
    }

    [Fact]
    public async Task Find_replace_and_extract()
    {
        Assert.Equal("a-b-c", await Run("find-replace", "a b c", ("find", " "), ("replace", "-")));
        Assert.Equal("x1 x2", await Run("find-replace", "a1 b2", ("find", @"[a-z](\d)"), ("replace", "x$1"), ("regex", "true")));
        await Assert.ThrowsAsync<ToolException>(() => Run("find-replace", "x", ("find", "("), ("regex", "true")));
        Assert.Equal("a@b.co\nme@x.org", await Run("extract-emails", "mail a@b.co or me@x.org, a@b.co."));
        Assert.Equal("https://x.com/a?b=1", await Run("extract-urls", "see https://x.com/a?b=1."));
        Assert.Equal("#one\n#two", await Run("extract-hashtags", "#one and #two"));
        Assert.Equal("Title\nBody & more", await Run("strip-html-tags", "<h1>Title</h1><p>Body &amp; more</p><script>x()</script>"));
    }

    [Theory]
    [InlineData("Héllo Wörld & Friends!", "hello-world-and-friends")]
    [InlineData("  --Already--slug--  ", "already-slug")]
    public void Slugs(string input, string expected) => Assert.Equal(expected, TextTools.Slug(input));

    [Fact]
    public void Fancy_text_maps_and_folds_back()
    {
        var bold = Fancy.Map("Hi 5", Fancy.Style.Bold);
        Assert.Equal("𝐇𝐢 𝟓", bold);
        Assert.Equal("Hi 5", Fancy.ToPlain(bold));
        Assert.Equal("Abc", Fancy.ToPlain(Fancy.Map("Abc", Fancy.Style.Circled)));
        Assert.Equal("hello", Fancy.ToPlain(Fancy.SmallCaps("hello")));
        Assert.Equal("ɥ", Fancy.UpsideDown("h"));
    }

    [Fact]
    public async Task Thread_splitter_respects_limit()
    {
        var text = string.Join(' ', Enumerable.Repeat("word", 200));
        var posts = (await Run("thread-splitter", text, ("limit", "100"))).Split("\n\n");
        Assert.True(posts.Length > 1);
        Assert.All(posts, p => Assert.True(p.Length <= 100, p));
        Assert.EndsWith($"1/{posts.Length}", posts[0]);
    }

    [Fact]
    public async Task Encoders_round_trip()
    {
        const string text = "Hello, wörld 👋";
        Assert.Equal(text, await Run("base64", await Run("base64", text), ("mode", "decode")));
        Assert.Equal(text, await Run("base64-decode", await Run("base64", text, ("urlSafe", "true"))));
        Assert.Equal("JBSWY3DP", await Run("base32-encoder", "Hello"));
        Assert.Equal(text, await Run("base32-encoder", await Run("base32-encoder", text), ("mode", "decode")));
        Assert.Equal(text, await Run("hex-decoder", await Run("hex-encoder", text)));
        Assert.Equal("a%20b%26c", await Run("url-encoder", "a b&c"));
        Assert.Equal("a b&c", await Run("url-decoder", "a+b%26c"));
        Assert.Equal("&lt;b&gt; &#233;", await Run("html-entities", "<b> é", ("allNonAscii", "true")));
        Assert.Equal("Uryyb", await Run("rot13", "Hello"));
        Assert.Equal("... --- ... / .-", await Run("morse-code", "SOS a"));
        Assert.Equal("SOS A", await Run("morse-code", "... --- ... / .-", ("mode", "decode")));
        Assert.Equal("01001000 01101001", await Run("binary-converter", "Hi"));
        Assert.Equal("Hi", await Run("binary-converter", "01001000 01101001", ("mode", "decode")));
        Assert.Equal("U+0041 U+1F44B", await Run("code-point-converter", "A👋"));
        Assert.Equal("A👋", await Run("code-point-converter", "U+0041 U+1F44B", ("mode", "decode")));
        Assert.Equal(text, await Run("unicode-converter", await Run("unicode-converter", text), ("mode", "decode")));
        Assert.Equal("line\\n\\\"q\\\"", await Run("json-escape", "line\n\"q\""));
        Assert.Equal("line\n\"q\"", await Run("json-unescape", "line\\n\\\"q\\\""));
        await Assert.ThrowsAsync<ToolException>(() => Run("base64-decode", "not base64!!"));
    }

    [Fact]
    public async Task Generators_follow_their_options()
    {
        var uuids = (await Run("uuid-generator", null, ("count", "5"), ("version", "v7"))).Split('\n');
        Assert.Equal(5, uuids.Length);
        Assert.All(uuids, u => Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-7[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$", u));

        var pw = await Run("password-generator", null, ("length", "12"), ("symbols", "false"));
        Assert.Equal(12, pw.Length);
        Assert.Matches("[A-Z]", pw);
        Assert.Matches("[a-z]", pw);
        Assert.Matches("[0-9]", pw);
        Assert.DoesNotMatch("[^A-Za-z0-9]", pw);
        await Assert.ThrowsAsync<ToolException>(() => Run("password-generator", null, ("length", "2")));

        Assert.Equal(6, (await Run("passphrase-generator", null, ("words", "6"), ("separator", " "))).Split(' ').Length);
        Assert.Equal(21, (await Run("nanoid-generator")).Length);

        var numbers = (await Run("random-number", null, ("min", "1"), ("max", "10"), ("count", "10"), ("unique", "true"))).Split('\n').Select(int.Parse).ToList();
        Assert.Equal(Enumerable.Range(1, 10), numbers.Order());
        await Assert.ThrowsAsync<ToolException>(() => Run("random-number", null, ("min", "1"), ("max", "3"), ("count", "4"), ("unique", "true")));

        var dice = await Run("dice-roller", null, ("dice", "3d6+2"));
        var total = int.Parse(Regex.Match(dice, @"Total: (\d+)").Groups[1].Value);
        Assert.InRange(total, 5, 20);
        Assert.StartsWith("Lorem ipsum dolor sit amet", await Run("lorem-ipsum", null, ("count", "2")));
        Assert.Equal(4, (await Run("lorem-ipsum", null, ("unit", "words"), ("count", "4"))).Split(' ').Length);
    }

    [Theory]
    [InlineData("md5", "", "d41d8cd98f00b204e9800998ecf8427e")]
    [InlineData("sha1", "abc", "a9993e364706816aba3e25717850c26c9cd0d89d")]
    [InlineData("sha256", "abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("crc32", "123456789", "cbf43926")]
    public async Task Hashes_match_known_values(string algorithm, string input, string expected) =>
        Assert.Equal(expected, await Run("hash-generator", input, ("algorithm", algorithm)));

    [Fact]
    public async Task Hmac_matches_known_value() =>
        Assert.Equal("f7bc83f430538424b13298e6aa6fb143ef4d59a14946175997479dbc2d1a3cd8",
            await Run("hash-generator", "The quick brown fox jumps over the lazy dog", ("algorithm", "sha256"), ("hmacKey", "key")));

    [Fact]
    public async Task File_hash_matches_text_hash()
    {
        var path = Path.Combine(_dir, "a.txt");
        File.WriteAllText(path, "abc");
        var result = await _catalog.Get("file-hash").RunAsync(new ToolRequest(null, [path],
            new Dictionary<string, string> { ["expected"] = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD" }));
        Assert.Contains("MATCH", result.Text);
        Assert.DoesNotContain("no match", result.Text);
    }

    [Fact]
    public async Task Jwt_sign_then_inspect()
    {
        var token = await Run("jwt-generator", """{"sub":"42","name":"Ann"}""", ("secret", "s3cret"), ("algorithm", "HS384"));
        Assert.Equal(3, token.Split('.').Length);
        var good = await Run("jwt-decoder", token, ("secret", "s3cret"));
        Assert.Contains("\"sub\": \"42\"", good);
        Assert.Contains("Signature: valid", good);
        Assert.Contains("(still valid)", good);
        Assert.Contains("NOT valid", await Run("jwt-decoder", token, ("secret", "wrong")));
        await Assert.ThrowsAsync<ToolException>(() => Run("jwt-decoder", "abc"));
    }

    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(2000000000L, "69279037")]
    public void Totp_matches_rfc_6238(long time, string code) =>
        Assert.Equal(code, Totp.Code(Encoding.ASCII.GetBytes("12345678901234567890"), time, 8));

    [Fact]
    public async Task Totp_tool_reads_base32_secret()
    {
        var secret = Base32.Encode(Encoding.ASCII.GetBytes("12345678901234567890"));
        var output = await Run("totp-generator", null, ("secret", secret), ("digits", "8"), ("time", "59"));
        Assert.StartsWith("94287082", output);
    }

    [Fact]
    public async Task Text_encryption_round_trip()
    {
        var sealedText = await Run("encrypt-text", "top secret ✓", ("password", "pw"));
        Assert.DoesNotContain("secret", sealedText);
        Assert.Equal("top secret ✓", await Run("decrypt-text", sealedText, ("password", "pw")));
        var ex = await Assert.ThrowsAsync<ToolException>(() => Run("decrypt-text", sealedText, ("password", "nope")));
        Assert.Contains("Wrong password", ex.Message);
    }

    [Fact]
    public async Task File_encryption_round_trip_and_detects_damage()
    {
        var original = RandomNumberGenerator.GetBytes((1 << 20) * 2 + 1234); // three chunks
        var path = Path.Combine(_dir, "data.bin");
        File.WriteAllBytes(path, original);
        var values = new Dictionary<string, string> { ["password"] = "hunter2" };

        var locked = (await _catalog.Get("encrypt-file").RunAsync(new ToolRequest(null, [path], values))).Files.Single();
        Assert.EndsWith("data.bin.locked", locked);

        var outDir = Directory.CreateDirectory(Path.Combine(_dir, "out")).FullName;
        var opened = (await _catalog.Get("decrypt-file").RunAsync(new ToolRequest(null, [locked], values, outDir))).Files.Single();
        Assert.Equal(Path.Combine(outDir, "data.bin"), opened);
        Assert.Equal(original, File.ReadAllBytes(opened));

        // Cut off the last chunk: must be refused, not silently shortened.
        var bytes = File.ReadAllBytes(locked);
        var cut = Path.Combine(_dir, "cut.locked");
        File.WriteAllBytes(cut, bytes[..(bytes.Length - 1234 - 20)]);
        await Assert.ThrowsAsync<ToolException>(() => _catalog.Get("decrypt-file").RunAsync(new ToolRequest(null, [cut], values, outDir)));
        Assert.False(File.Exists(Path.Combine(outDir, "cut")));

        await Assert.ThrowsAsync<ToolException>(() => _catalog.Get("decrypt-file").RunAsync(
            new ToolRequest(null, [locked], new Dictionary<string, string> { ["password"] = "bad" }, outDir)));
    }

    [Fact]
    public async Task Empty_file_encrypts()
    {
        var path = Path.Combine(_dir, "empty.txt");
        File.WriteAllBytes(path, []);
        var values = new Dictionary<string, string> { ["password"] = "x" };
        var locked = (await _catalog.Get("encrypt-file").RunAsync(new ToolRequest(null, [path], values))).Files.Single();
        File.Delete(path);
        var opened = (await _catalog.Get("decrypt-file").RunAsync(new ToolRequest(null, [locked], values))).Files.Single();
        Assert.Empty(File.ReadAllBytes(opened));
    }

    [Fact]
    public async Task Keys_are_valid_pem_and_ssh()
    {
        var rsa = await Run("rsa-key-generator", null, ("bits", "2048"));
        Assert.Contains("-----BEGIN PRIVATE KEY-----", rsa);
        Assert.Contains("-----BEGIN PUBLIC KEY-----", rsa);
        using var check = RSA.Create();
        check.ImportFromPem(rsa[..(rsa.IndexOf("-----END PRIVATE KEY-----") + 25)]);
        Assert.Equal(2048, check.KeySize);

        var ssh = await Run("ssh-key-generator", null, ("bits", "2048"), ("comment", "me@pc"));
        Assert.Matches(@"\nssh-rsa AAAAB3NzaC1yc2E[A-Za-z0-9+/=]+ me@pc$", ssh);
    }

    [Fact]
    public async Task Number_params_are_checked()
    {
        var ex = await Assert.ThrowsAsync<ToolException>(() => Run("password-generator", null, ("length", "abc")));
        Assert.Contains("not a number", ex.Message);
        await Assert.ThrowsAsync<ToolException>(() => Run("password-generator", null, ("length", "99999")));
        await Assert.ThrowsAsync<ToolException>(() => Run("case-converter", "x", ("to", "nope")));
    }
}
