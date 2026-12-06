using System.Text;
using Tools.Core.Toolkit;

namespace Tools.Engines.Toolkit;

/// <summary>Makes sounds from nothing (tones, DTMF, binaural beats, noise) and writes them as 16-bit WAV. Needs no engine.</summary>
public static class Synth
{
    public const int Rate = 44100;

    public static float[] Tone(string wave, double hz, double seconds, double volume)
    {
        var s = new float[Samples(seconds)];
        for (var i = 0; i < s.Length; i++)
        {
            var phase = hz * i / Rate % 1.0;
            s[i] = (float)(volume * Shape(wave, phase));
        }
        return Fade(s);
    }

    private static double Shape(string wave, double phase) => wave switch
    {
        "square" => phase < 0.5 ? 1 : -1,
        "sawtooth" => 2 * phase - 1,
        "triangle" => phase < 0.5 ? 4 * phase - 1 : 3 - 4 * phase,
        _ => Math.Sin(2 * Math.PI * phase),
    };

    /// <summary>A sine that glides from one pitch to another, evenly by octave when <paramref name="logarithmic"/>.</summary>
    public static float[] Sweep(double fromHz, double toHz, double seconds, double volume, bool logarithmic)
    {
        var s = new float[Samples(seconds)];
        var phase = 0.0;
        for (var i = 0; i < s.Length; i++)
        {
            var t = s.Length <= 1 ? 0 : i / (double)(s.Length - 1);
            var hz = logarithmic ? fromHz * Math.Pow(toHz / fromHz, t) : fromHz + (toHz - fromHz) * t;
            phase += hz / Rate;
            s[i] = (float)(volume * Math.Sin(2 * Math.PI * phase));
        }
        return Fade(s);
    }

    private static readonly Dictionary<char, (int Low, int High)> Keys = new()
    {
        ['1'] = (697, 1209), ['2'] = (697, 1336), ['3'] = (697, 1477), ['A'] = (697, 1633),
        ['4'] = (770, 1209), ['5'] = (770, 1336), ['6'] = (770, 1477), ['B'] = (770, 1633),
        ['7'] = (852, 1209), ['8'] = (852, 1336), ['9'] = (852, 1477), ['C'] = (852, 1633),
        ['*'] = (941, 1209), ['0'] = (941, 1336), ['#'] = (941, 1477), ['D'] = (941, 1633),
    };

    /// <summary>Phone keypad tones. A space, comma or dash adds a longer pause.</summary>
    public static float[] Dtmf(string digits, int toneMs, int gapMs, double volume)
    {
        var output = new List<float>();
        foreach (var raw in digits.ToUpperInvariant())
        {
            if (raw is ' ' or ',' or '-') { output.AddRange(new float[Samples(gapMs * 3 / 1000.0)]); continue; }
            if (!Keys.TryGetValue(raw, out var k)) throw new ToolException($"'{raw}' is not a phone key. Use 0-9, *, #, A-D.");
            var tone = new float[Samples(toneMs / 1000.0)];
            for (var i = 0; i < tone.Length; i++)
                tone[i] = (float)(volume / 2 * (Math.Sin(2 * Math.PI * k.Low * i / Rate) + Math.Sin(2 * Math.PI * k.High * i / Rate)));
            output.AddRange(Fade(tone, 0.005));
            output.AddRange(new float[Samples(gapMs / 1000.0)]);
        }
        if (output.Count == 0) throw new ToolException("Type the digits to dial.");
        return [.. output];
    }

    /// <summary>Slightly different tones in each ear; the brain hears the difference as a beat. Needs headphones.</summary>
    public static (float[] Left, float[] Right) Binaural(double baseHz, double beatHz, double seconds, double volume) =>
        (Tone("sine", baseHz - beatHz / 2, seconds, volume), Tone("sine", baseHz + beatHz / 2, seconds, volume));

    public static float[] Noise(string color, double seconds, double volume, int? seed = null)
    {
        var random = seed is { } sd ? new Random(sd) : new Random();
        var s = new float[Samples(seconds)];
        double b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0, brown = 0;
        for (var i = 0; i < s.Length; i++)
        {
            var white = random.NextDouble() * 2 - 1;
            double v;
            switch (color)
            {
                case "pink": // Paul Kellet's filter
                    b0 = 0.99886 * b0 + white * 0.0555179; b1 = 0.99332 * b1 + white * 0.0750759;
                    b2 = 0.96900 * b2 + white * 0.1538520; b3 = 0.86650 * b3 + white * 0.3104856;
                    b4 = 0.55000 * b4 + white * 0.5329522; b5 = -0.7616 * b5 - white * 0.0168980;
                    v = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.11;
                    b6 = white * 0.115926;
                    break;
                case "brown":
                    brown = (brown + 0.02 * white) / 1.02;
                    v = brown * 3.5;
                    break;
                default:
                    v = white;
                    break;
            }
            s[i] = (float)(volume * Math.Clamp(v, -1, 1));
        }
        return Fade(s);
    }

    /// <summary>Writes mono, or stereo when <paramref name="right"/> is given.</summary>
    public static void WriteWav(string path, float[] left, float[]? right = null)
    {
        var channels = right is null ? 1 : 2;
        var frames = right is null ? left.Length : Math.Min(left.Length, right.Length);
        var dataBytes = frames * channels * 2;
        using var stream = File.Create(path);
        using var w = new BinaryWriter(stream, Encoding.ASCII);
        w.Write("RIFF"u8.ToArray()); w.Write(36 + dataBytes); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)channels);
        w.Write(Rate); w.Write(Rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(dataBytes);
        for (var i = 0; i < frames; i++)
        {
            w.Write(Pcm(left[i]));
            if (right is not null) w.Write(Pcm(right[i]));
        }
    }

    private static short Pcm(float v) => (short)Math.Round(Math.Clamp(v, -1f, 1f) * short.MaxValue);

    private static int Samples(double seconds) => Math.Max(0, (int)Math.Round(seconds * Rate));

    /// <summary>A short fade at both ends so the sound doesn't click.</summary>
    private static float[] Fade(float[] s, double seconds = 0.01)
    {
        var n = Math.Min(Samples(seconds), s.Length / 2);
        for (var i = 0; i < n; i++)
        {
            var g = (float)i / n;
            s[i] *= g;
            s[^(i + 1)] *= g;
        }
        return s;
    }
}
