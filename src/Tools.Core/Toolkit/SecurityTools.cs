using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Tools.Core.Toolkit;

/// <summary>Hashes, HMAC, JWT, TOTP, keys and password-based encryption of text and files.</summary>
public static class SecurityTools
{
    public const string Category = "Security";
    private static readonly string[] HashNames = ["md5", "sha1", "sha256", "sha384", "sha512", "crc32"];

    public static IEnumerable<ITool> All()
    {
        yield return new TextTool("hash-generator", "Hash generator", Category,
            (s, a) => HashText(s, a.Choice("algorithm"), a.Text("hmacKey"), a.Bool("uppercase")),
            new ToolParam("algorithm", "Algorithm", ParamType.Choice, "all", ["all", .. HashNames]),
            new ToolParam("hmacKey", "HMAC key (optional)"),
            new ToolParam("uppercase", "Uppercase", ParamType.Bool, "false"));
        yield return new FileTool("file-hash", "File hash", Category, ToolInput.Files,
            (r, a, ct) => FileHashes(r.InputFiles, a.Choice("algorithm"), a.Text("expected"), ct),
            new ToolParam("algorithm", "Algorithm", ParamType.Choice, "sha256", ["all", .. HashNames]),
            new ToolParam("expected", "Compare with (optional)"));
        yield return new TextTool("jwt-decoder", "JWT decoder", Category, (s, a) => Jwt.Inspect(s, a.Text("secret")),
            new ToolParam("secret", "Secret to verify HS signatures (optional)"));
        yield return new TextTool("jwt-inspect", "JWT inspector", Category, (s, a) => Jwt.Inspect(s, a.Text("secret")),
            new ToolParam("secret", "Secret to verify HS signatures (optional)"));
        yield return new TextTool("jwt-generator", "JWT generator", Category,
            (s, a) => Jwt.Sign(s, a.Text("secret"), a.Choice("algorithm"), a.Int("expiresInMinutes")),
            new ToolParam("secret", "Secret"),
            new ToolParam("algorithm", "Algorithm", ParamType.Choice, "HS256", ["HS256", "HS384", "HS512"]),
            new ToolParam("expiresInMinutes", "Expires in minutes (0 = no exp)", ParamType.Number, "60", Min: 0, Max: 5_256_000));
        yield return new GeneratorTool("totp-generator", "TOTP code generator", Category,
            a => Totp.Describe(a.Text("secret"), a.Int("digits"), a.Int("period"), a.Choice("algorithm"), a.Text("time")),
            new ToolParam("secret", "Secret (Base32)"),
            new ToolParam("digits", "Digits", ParamType.Number, "6", Min: 6, Max: 8),
            new ToolParam("period", "Period (seconds)", ParamType.Number, "30", Min: 10, Max: 300),
            new ToolParam("algorithm", "Algorithm", ParamType.Choice, "SHA1", ["SHA1", "SHA256", "SHA512"]),
            new ToolParam("time", "Unix time (blank = now)"));
        yield return new TextTool("encrypt-text", "Encrypt text", Category, (s, a) => Crypto.EncryptText(s, a.Text("password")),
            new ToolParam("password", "Password"));
        yield return new TextTool("decrypt-text", "Decrypt text", Category, (s, a) => Crypto.DecryptText(s, a.Text("password")),
            new ToolParam("password", "Password"));
        yield return new FileTool("encrypt-file", "Encrypt file", Category, ToolInput.Files,
            async (r, a, ct) =>
            {
                var outputs = new List<string>();
                foreach (var f in r.InputFiles)
                {
                    var target = Output(f, r.OutputFolder, Path.GetFileName(f) + ".locked");
                    await Crypto.EncryptFileAsync(f, target, a.Text("password"), ct);
                    outputs.Add(target);
                }
                return new ToolResult(null, outputs);
            }, new ToolParam("password", "Password"));
        yield return new FileTool("decrypt-file", "Decrypt file", Category, ToolInput.Files,
            async (r, a, ct) =>
            {
                var outputs = new List<string>();
                foreach (var f in r.InputFiles)
                {
                    var name = Path.GetFileName(f);
                    name = name.EndsWith(".locked", StringComparison.OrdinalIgnoreCase) ? name[..^7] : name + ".decrypted";
                    var target = Output(f, r.OutputFolder, name);
                    await Crypto.DecryptFileAsync(f, target, a.Text("password"), ct);
                    outputs.Add(target);
                }
                return new ToolResult(null, outputs);
            }, new ToolParam("password", "Password"));
        yield return new GeneratorTool("rsa-key-generator", "RSA key pair", Category, a => Keys.Rsa(a.Int("bits")),
            new ToolParam("bits", "Key size", ParamType.Choice, "3072", ["2048", "3072", "4096"]));
        yield return new GeneratorTool("key-pair-generator", "EC key pair", Category, a => Keys.Ec(a.Choice("curve")),
            new ToolParam("curve", "Curve", ParamType.Choice, "P-256", ["P-256", "P-384", "P-521"]));
        yield return new GeneratorTool("ssh-key-generator", "SSH key pair (RSA)", Category, a => Keys.Ssh(a.Int("bits"), a.Text("comment")),
            new ToolParam("bits", "Key size", ParamType.Choice, "3072", ["2048", "3072", "4096"]),
            new ToolParam("comment", "Comment", ParamType.Text, "tools"));
    }

    /// <summary>Where a file tool writes: the chosen folder, or next to the input, never over an existing file.</summary>
    public static string Output(string input, string? folder, string fileName)
    {
        var dir = string.IsNullOrEmpty(folder) ? Path.GetDirectoryName(Path.GetFullPath(input))! : folder;
        Directory.CreateDirectory(dir);
        return Conversion.OutputPathResolver.Named(input, Path.GetFileNameWithoutExtension(fileName),
            Path.GetExtension(fileName).TrimStart('.'), dir, File.Exists);
    }

    public static byte[] Hash(string algorithm, byte[] data, byte[]? key = null) => (algorithm, key is { Length: > 0 }) switch
    {
        ("md5", false) => MD5.HashData(data),
        ("sha1", false) => SHA1.HashData(data),
        ("sha256", false) => SHA256.HashData(data),
        ("sha384", false) => SHA384.HashData(data),
        ("sha512", false) => SHA512.HashData(data),
        ("md5", true) => HMACMD5.HashData(key!, data),
        ("sha1", true) => HMACSHA1.HashData(key!, data),
        ("sha256", true) => HMACSHA256.HashData(key!, data),
        ("sha384", true) => HMACSHA384.HashData(key!, data),
        ("sha512", true) => HMACSHA512.HashData(key!, data),
        ("crc32", false) => Crc32.Hash(data),
        ("crc32", true) => throw new ToolException("CRC32 has no keyed (HMAC) form."),
        _ => throw new ToolException($"Unknown algorithm \"{algorithm}\"."),
    };

    private static string HashText(string s, string algorithm, string hmacKey, bool upper)
    {
        var data = Encoding.UTF8.GetBytes(s);
        var key = hmacKey.Length > 0 ? Encoding.UTF8.GetBytes(hmacKey) : null;
        string Hex(byte[] h) => upper ? Convert.ToHexString(h) : Convert.ToHexString(h).ToLowerInvariant();
        if (algorithm != "all") return Hex(Hash(algorithm, data, key));
        return string.Join("\n", HashNames.Where(n => key == null || n != "crc32").Select(n => $"{n.ToUpperInvariant()}: {Hex(Hash(n, data, key))}"));
    }

    private static async Task<ToolResult> FileHashes(IReadOnlyList<string> files, string algorithm, string expected, CancellationToken ct)
    {
        var lines = new List<string>();
        var names = algorithm == "all" ? HashNames : new[] { algorithm };
        foreach (var file in files)
        {
            foreach (var n in names)
            {
                var hex = Convert.ToHexString(await HashFileAsync(file, n, ct)).ToLowerInvariant();
                var match = expected.Trim().Length == 0 ? "" : string.Equals(hex, expected.Trim(), StringComparison.OrdinalIgnoreCase) ? "  MATCH" : "  no match";
                lines.Add($"{Path.GetFileName(file)}  {n.ToUpperInvariant()}  {hex}{match}");
            }
        }
        return ToolResult.OfText(string.Join("\n", lines));
    }

    public static async Task<byte[]> HashFileAsync(string path, string algorithm, CancellationToken ct = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        if (algorithm == "crc32")
        {
            var crc = new Crc32();
            var buffer = new byte[1 << 16];
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0) crc.Append(buffer.AsSpan(0, read));
            return crc.Result();
        }
        using var hash = IncrementalHash.CreateHash(algorithm switch
        {
            "md5" => HashAlgorithmName.MD5,
            "sha1" => HashAlgorithmName.SHA1,
            "sha384" => HashAlgorithmName.SHA384,
            "sha512" => HashAlgorithmName.SHA512,
            _ => HashAlgorithmName.SHA256,
        });
        var buf = new byte[1 << 16];
        int n;
        while ((n = await stream.ReadAsync(buf, ct)) > 0) hash.AppendData(buf, 0, n);
        return hash.GetHashAndReset();
    }
}

/// <summary>CRC-32 (IEEE, the one ZIP uses).</summary>
public sealed class Crc32
{
    private static readonly uint[] Table = Enumerable.Range(0, 256).Select(i =>
    {
        var c = (uint)i;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    }).ToArray();

    private uint _crc = 0xFFFFFFFFu;

    public void Append(ReadOnlySpan<byte> data)
    {
        foreach (var b in data) _crc = Table[(_crc ^ b) & 0xFF] ^ (_crc >> 8);
    }

    public byte[] Result()
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, _crc ^ 0xFFFFFFFFu);
        return bytes;
    }

    public static byte[] Hash(byte[] data)
    {
        var c = new Crc32();
        c.Append(data);
        return c.Result();
    }
}

public static class Jwt
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };

    private static string B64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string Inspect(string token, string secret)
    {
        var parts = token.Trim().Split('.');
        if (parts.Length != 3) throw new ToolException("A JWT has three parts separated by dots.");
        JsonNode header, payload;
        try
        {
            header = JsonNode.Parse(EncodingTools.Base64Bytes(parts[0]))!;
            payload = JsonNode.Parse(EncodingTools.Base64Bytes(parts[1]))!;
        }
        catch (JsonException) { throw new ToolException("The header or payload is not valid JSON."); }

        var sb = new StringBuilder();
        sb.AppendLine("Header:").AppendLine(header.ToJsonString(Pretty)).AppendLine();
        sb.AppendLine("Payload:").AppendLine(payload.ToJsonString(Pretty));
        var now = DateTimeOffset.UtcNow;
        foreach (var claim in new[] { "iat", "nbf", "exp" })
        {
            if (payload[claim] is JsonValue v && v.TryGetValue<long>(out var seconds))
            {
                var when = DateTimeOffset.FromUnixTimeSeconds(seconds);
                var note = claim == "exp" ? (when < now ? "  (expired)" : "  (still valid)") : claim == "nbf" && when > now ? "  (not valid yet)" : "";
                sb.AppendLine().Append($"{claim}: {when:yyyy-MM-dd HH:mm:ss} UTC{note}");
            }
        }
        var alg = header["alg"]?.GetValue<string>() ?? "";
        if (secret.Length > 0)
        {
            if (!alg.StartsWith("HS", StringComparison.Ordinal)) sb.AppendLine().Append($"Signature: cannot check {alg} with a shared secret.");
            else
            {
                var expected = B64Url(Sign(alg, Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes(parts[0] + "." + parts[1])));
                var ok = CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(parts[2]));
                sb.AppendLine().Append(ok ? "Signature: valid" : "Signature: NOT valid for this secret");
            }
        }
        return sb.ToString().TrimEnd();
    }

    private static byte[] Sign(string alg, byte[] key, byte[] data) => alg switch
    {
        "HS256" => HMACSHA256.HashData(key, data),
        "HS384" => HMACSHA384.HashData(key, data),
        "HS512" => HMACSHA512.HashData(key, data),
        _ => throw new ToolException($"Unsupported algorithm {alg}."),
    };

    public static string Sign(string payloadJson, string secret, string alg, int expiresInMinutes, DateTimeOffset? now = null)
    {
        if (secret.Length == 0) throw new ToolException("Type a secret to sign with.");
        JsonObject payload;
        try { payload = (JsonNode.Parse(string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson) as JsonObject) ?? throw new ToolException("The payload must be a JSON object."); }
        catch (JsonException) { throw new ToolException("The payload is not valid JSON."); }
        var t = now ?? DateTimeOffset.UtcNow;
        payload["iat"] ??= t.ToUnixTimeSeconds();
        if (expiresInMinutes > 0) payload["exp"] ??= t.AddMinutes(expiresInMinutes).ToUnixTimeSeconds();
        var header = B64Url(Encoding.UTF8.GetBytes($$"""{"alg":"{{alg}}","typ":"JWT"}"""));
        var body = B64Url(Encoding.UTF8.GetBytes(payload.ToJsonString()));
        var signature = B64Url(Sign(alg, Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes(header + "." + body)));
        return $"{header}.{body}.{signature}";
    }
}

/// <summary>RFC 6238 time-based one-time codes, the ones authenticator apps show.</summary>
public static class Totp
{
    public static string Code(byte[] key, long unixSeconds, int digits = 6, int period = 30, string algorithm = "SHA1")
    {
        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, unixSeconds / period);
        var hash = algorithm switch
        {
            "SHA256" => HMACSHA256.HashData(key, counter),
            "SHA512" => HMACSHA512.HashData(key, counter),
            _ => HMACSHA1.HashData(key, counter),
        };
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % (int)Math.Pow(10, digits)).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0');
    }

    public static string Describe(string secret, int digits, int period, string algorithm, string time)
    {
        if (secret.Trim().Length == 0) throw new ToolException("Paste the Base32 secret.");
        var key = Base32.Decode(secret);
        long now;
        if (time.Trim().Length == 0) now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        else if (!long.TryParse(time.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out now)) throw new ToolException("Time must be Unix seconds.");
        var left = period - (int)(now % period);
        return $"{Code(key, now, digits, period, algorithm)}\nValid for {left} more seconds\nNext: {Code(key, now + period, digits, period, algorithm)}";
    }
}

/// <summary>
/// Password-based encryption. AES-256-GCM with a key from PBKDF2-SHA256 (600,000 rounds).
/// Files are sealed in 1 MB chunks; each chunk's nonce and associated data bind its position and
/// whether it is the last one, so chunks cannot be reordered, dropped or cut off unnoticed.
/// </summary>
public static class Crypto
{
    private const int Iterations = 600_000;
    private const int SaltSize = 16, NonceSize = 12, TagSize = 16, ChunkSize = 1 << 20;
    private static readonly byte[] TextMagic = "TLT1"u8.ToArray();
    private static readonly byte[] FileMagic = "TOOLSLOCK1"u8.ToArray();

    private static byte[] DeriveKey(string password, byte[] salt)
    {
        if (password.Length == 0) throw new ToolException("Type a password.");
        return Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, 32);
    }

    public static string EncryptText(string text, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var plain = Encoding.UTF8.GetBytes(text);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(DeriveKey(password, salt), TagSize)) aes.Encrypt(nonce, plain, cipher, tag, TextMagic);
        byte[] sealedData = [.. TextMagic, .. salt, .. nonce, .. tag, .. cipher];
        return Convert.ToBase64String(sealedData);
    }

    public static string DecryptText(string encoded, string password)
    {
        var data = EncodingTools.Base64Bytes(encoded);
        var header = TextMagic.Length + SaltSize + NonceSize + TagSize;
        if (data.Length < header || !data.AsSpan(0, TextMagic.Length).SequenceEqual(TextMagic))
            throw new ToolException("This text was not encrypted with this app.");
        var salt = data.AsSpan(TextMagic.Length, SaltSize).ToArray();
        var nonce = data.AsSpan(TextMagic.Length + SaltSize, NonceSize);
        var tag = data.AsSpan(TextMagic.Length + SaltSize + NonceSize, TagSize);
        var cipher = data.AsSpan(header);
        var plain = new byte[cipher.Length];
        try
        {
            using var aes = new AesGcm(DeriveKey(password, salt), TagSize);
            aes.Decrypt(nonce, cipher, tag, plain, TextMagic);
        }
        catch (AuthenticationTagMismatchException) { throw new ToolException("Wrong password, or the text was changed."); }
        return Encoding.UTF8.GetString(plain);
    }

    private static byte[] ChunkNonce(byte[] baseNonce, long index)
    {
        var nonce = (byte[])baseNonce.Clone();
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, index);
        for (var i = 0; i < 8; i++) nonce[NonceSize - 8 + i] ^= counter[i];
        return nonce;
    }

    private static byte[] ChunkData(byte[] header, long index, bool last)
    {
        var ad = new byte[header.Length + 9];
        header.CopyTo(ad, 0);
        BinaryPrimitives.WriteInt64BigEndian(ad.AsSpan(header.Length), index);
        ad[^1] = last ? (byte)1 : (byte)0;
        return ad;
    }

    public static async Task EncryptFileAsync(string input, string output, string password, CancellationToken ct = default)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var baseNonce = RandomNumberGenerator.GetBytes(NonceSize);
        byte[] header = [.. FileMagic, .. salt, .. baseNonce];
        using var aes = new AesGcm(DeriveKey(password, salt), TagSize);
        var temp = output + ".part";
        try
        {
            await using (var src = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true))
            await using (var dst = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, true))
            {
                await dst.WriteAsync(header, ct);
                var current = new byte[ChunkSize];
                var currentLength = await ReadFullAsync(src, current, ct);
                var next = new byte[ChunkSize];
                long index = 0;
                while (true)
                {
                    var nextLength = currentLength == ChunkSize ? await ReadFullAsync(src, next, ct) : 0;
                    var last = nextLength == 0;
                    var cipher = new byte[currentLength];
                    var tag = new byte[TagSize];
                    aes.Encrypt(ChunkNonce(baseNonce, index), current.AsSpan(0, currentLength), cipher, tag, ChunkData(header, index, last));
                    var len = new byte[4];
                    BinaryPrimitives.WriteInt32BigEndian(len, currentLength);
                    await dst.WriteAsync(len, ct);
                    await dst.WriteAsync(tag, ct);
                    await dst.WriteAsync(cipher, ct);
                    if (last) break;
                    (current, next) = (next, current);
                    currentLength = nextLength;
                    index++;
                }
            }
            File.Move(temp, output);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static async Task DecryptFileAsync(string input, string output, string password, CancellationToken ct = default)
    {
        var temp = output + ".part";
        try
        {
            await using (var src = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, true))
            {
                var header = new byte[FileMagic.Length + SaltSize + NonceSize];
                if (await ReadFullAsync(src, header, ct) != header.Length || !header.AsSpan(0, FileMagic.Length).SequenceEqual(FileMagic))
                    throw new ToolException("This file was not locked with this app.");
                var salt = header.AsSpan(FileMagic.Length, SaltSize).ToArray();
                var baseNonce = header.AsSpan(FileMagic.Length + SaltSize, NonceSize).ToArray();
                using var aes = new AesGcm(DeriveKey(password, salt), TagSize);
                await using var dst = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, true);
                long index = 0;
                var lenBuf = new byte[4];
                var tag = new byte[TagSize];
                var done = false;
                while (!done)
                {
                    if (await ReadFullAsync(src, lenBuf, ct) != 4) throw new ToolException("The locked file is cut short.");
                    var len = BinaryPrimitives.ReadInt32BigEndian(lenBuf);
                    if (len is < 0 or > ChunkSize) throw new ToolException("The locked file is damaged.");
                    if (await ReadFullAsync(src, tag, ct) != TagSize) throw new ToolException("The locked file is cut short.");
                    var cipher = new byte[len];
                    if (await ReadFullAsync(src, cipher, ct) != len) throw new ToolException("The locked file is cut short.");
                    var last = src.Position == src.Length;
                    var plain = new byte[len];
                    try { aes.Decrypt(ChunkNonce(baseNonce, index), cipher, tag, plain, ChunkData(header, index, last)); }
                    catch (AuthenticationTagMismatchException)
                    {
                        throw new ToolException(index == 0 ? "Wrong password, or the file was changed." : "The locked file was changed or cut short.");
                    }
                    await dst.WriteAsync(plain, ct);
                    index++;
                    done = last;
                }
            }
            File.Move(temp, output);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static async Task<int> ReadFullAsync(Stream s, byte[] buffer, CancellationToken ct)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = await s.ReadAsync(buffer.AsMemory(total), ct);
            if (n == 0) break;
            total += n;
        }
        return total;
    }
}

public static class Keys
{
    public static string Rsa(int bits)
    {
        using var rsa = RSA.Create(bits);
        return rsa.ExportPkcs8PrivateKeyPem() + "\n\n" + rsa.ExportSubjectPublicKeyInfoPem();
    }

    public static string Ec(string curve)
    {
        using var ec = ECDsa.Create(curve switch
        {
            "P-384" => ECCurve.NamedCurves.nistP384,
            "P-521" => ECCurve.NamedCurves.nistP521,
            _ => ECCurve.NamedCurves.nistP256,
        });
        return ec.ExportPkcs8PrivateKeyPem() + "\n\n" + ec.ExportSubjectPublicKeyInfoPem();
    }

    /// <summary>An RSA key in the formats OpenSSH reads: PKCS#1 PEM private key and an "ssh-rsa" public line.</summary>
    public static string Ssh(int bits, string comment)
    {
        using var rsa = RSA.Create(bits);
        var p = rsa.ExportParameters(false);
        using var ms = new MemoryStream();
        void Write(byte[] data)
        {
            var len = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
            ms.Write(len);
            ms.Write(data);
        }
        static byte[] Mpint(byte[] v) => v.Length > 0 && (v[0] & 0x80) != 0 ? [0, .. v] : v;
        Write("ssh-rsa"u8.ToArray());
        Write(Mpint(p.Exponent!));
        Write(Mpint(p.Modulus!));
        var publicLine = $"ssh-rsa {Convert.ToBase64String(ms.ToArray())} {comment}".TrimEnd();
        return rsa.ExportRSAPrivateKeyPem() + "\n\n" + publicLine;
    }
}
