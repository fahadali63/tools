using Tools.Core.Toolkit;
using Tools.Engines;
using Tools.Engines.Toolkit;
using Xunit;

namespace Tools.Core.Tests;

public class MediaToolsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-media").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    /// <summary>FFmpeg from PATH (CI installs it). Tests that need it return early when it's missing.</summary>
    private static readonly string? FfmpegPath = (Environment.GetEnvironmentVariable("PATH") ?? "")
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(d => Path.Combine(d, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg"))
        .FirstOrDefault(File.Exists);

    private readonly ToolCatalog _catalog = new(MediaTools.All(() => FfmpegPath));
    private readonly Ffmpeg _ff = new(() => FfmpegPath);

    private async Task<ToolResult> Run(string id, IReadOnlyList<string> files, params (string Key, string Value)[] values) =>
        await _catalog.Get(id).RunAsync(new ToolRequest(null, files, values.ToDictionary(v => v.Key, v => v.Value), _dir));

    private async Task<MediaInfo> Probe(string file) => await _ff.ProbeAsync(file, CancellationToken.None);

    /// <summary>3 seconds, 320x240 at 25 fps, with a 440 Hz tone.</summary>
    private async Task<string> SampleVideo()
    {
        var path = Path.Combine(_dir, "clip.mp4");
        await _ff.RunAsync(["-f", "lavfi", "-i", "testsrc=size=320x240:rate=25:duration=3", "-f", "lavfi", "-i", "sine=frequency=440:duration=3",
            "-shortest", "-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", path], path, CancellationToken.None);
        return path;
    }

    [Fact]
    public void Wav_tones_have_the_right_length_and_header()
    {
        var path = Path.Combine(_dir, "t.wav");
        Synth.WriteWav(path, Synth.Tone("sine", 1000, 0.5, 0.5));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(44 + Synth.Rate / 2 * 2, bytes.Length);

        // 1000 Hz for half a second crosses zero upwards about 500 times.
        var s = Synth.Tone("sine", 1000, 0.5, 0.5);
        var ups = Enumerable.Range(1, s.Length - 1).Count(i => s[i - 1] < 0 && s[i] >= 0);
        Assert.InRange(ups, 495, 505);
    }

    [Fact]
    public void Dtmf_and_noise()
    {
        var tones = Synth.Dtmf("12", 100, 50, 0.5);
        Assert.Equal(2 * (Synth.Rate / 10 + Synth.Rate / 20), tones.Length);
        Assert.Throws<ToolException>(() => Synth.Dtmf("1x", 100, 50, 0.5));
        foreach (var color in new[] { "white", "pink", "brown" })
        {
            var n = Synth.Noise(color, 0.2, 0.8, seed: 1);
            Assert.All(n, v => Assert.InRange(v, -0.8f, 0.8f));
            Assert.True(n.Max() > 0.01f, color);
        }
    }

    [Fact]
    public async Task Sound_generators_write_files()
    {
        var tone = await _catalog.Get("tone-generator").RunAsync(new ToolRequest(null, null, new Dictionary<string, string> { ["frequency"] = "440", ["duration"] = "1" }, _dir));
        Assert.Equal("tone-sine-440hz.wav", Path.GetFileName(tone.Files[0]));
        var beats = await _catalog.Get("binaural-beats").RunAsync(new ToolRequest(null, null, new Dictionary<string, string> { ["duration"] = "1" }, _dir));
        Assert.Equal(44 + Synth.Rate * 4, new FileInfo(beats.Files[0]).Length); // stereo, 16-bit
    }

    [Fact]
    public void Times_and_ffmpeg_text_are_read()
    {
        Assert.Equal(65.5, MediaTools.Time("1:05.5"));
        Assert.Equal(3723, MediaTools.Time("1:02:03"));
        Assert.Throws<ToolException>(() => MediaTools.Time("abc"));

        var file = Path.Combine(_dir, "x.mp4");
        File.WriteAllText(file, "x");
        var info = Ffmpeg.FromText(file, """
            Input #0, mov,mp4,m4a,3gp,3g2,mj2, from 'x.mp4':
              Duration: 00:01:02.50, start: 0.000000, bitrate: 500 kb/s
              Stream #0:0[0x1](und): Video: h264 (High) (avc1 / 0x31637661), yuv420p(progressive), 1280x720 [SAR 1:1 DAR 16:9], 400 kb/s, 29.97 fps, 29.97 tbr
              Stream #0:1[0x2](und): Audio: aac (LC) (mp4a / 0x6134706D), 48000 Hz, stereo, fltp, 96 kb/s
            """);
        Assert.Equal(62.5, info.Duration);
        Assert.Equal((1280, 720, 48000, 2), (info.Width, info.Height, info.SampleRate, info.Channels));
        Assert.True(info.HasVideo && info.HasAudio);
    }

    [Fact]
    public async Task Without_ffmpeg_the_tools_say_what_to_install()
    {
        var catalog = new ToolCatalog(MediaTools.All(() => null));
        var file = Path.Combine(_dir, "a.mp3");
        File.WriteAllText(file, "x");
        var e = await Assert.ThrowsAsync<ToolException>(() => catalog.Get("audio-volume").RunAsync(new ToolRequest(null, [file])));
        Assert.Contains("FFmpeg", e.Message);
    }

    [Fact]
    public async Task Video_edits()
    {
        if (FfmpegPath is null) return;
        var clip = await SampleVideo();
        var info = await Probe(clip);
        Assert.Equal((320, 240), (info.Width, info.Height));
        Assert.InRange(info.Duration, 2.9, 3.1);

        var trimmed = await Probe((await Run("video-trim", [clip], ("start", "1"), ("end", "2.5"))).Files[0]);
        Assert.InRange(trimmed.Duration, 1.3, 1.7);

        var cropped = await Probe((await Run("video-crop", [clip], ("aspect", "1:1"))).Files[0]);
        Assert.Equal((240, 240), (cropped.Width, cropped.Height));

        var rotated = await Probe((await Run("video-rotate", [clip], ("degrees", "90"))).Files[0]);
        Assert.Equal((240, 320), (rotated.Width, rotated.Height));

        var resized = await Probe((await Run("video-resize", [clip], ("width", "160"))).Files[0]);
        Assert.Equal((160, 120), (resized.Width, resized.Height));

        var fast = await Probe((await Run("video-speed", [clip], ("factor", "2"))).Files[0]);
        Assert.InRange(fast.Duration, 1.3, 1.7);

        Assert.False((await Probe((await Run("mute-video", [clip])).Files[0])).HasAudio);
        var mp3 = (await Run("extract-audio", [clip])).Files[0];
        Assert.EndsWith(".mp3", mp3);
        Assert.False((await Probe(mp3)).HasVideo);

        Assert.EndsWith(".webm", (await Run("video-converter", [clip], ("format", "webm"))).Files[0]);
        Assert.True((await Run("video-compress", [clip], ("level", "strong"))).Files.Count == 1);
        Assert.Equal(3, (await Run("video-thumbnails", [clip], ("count", "3"))).Files.Count);
        Assert.InRange((await Run("video-frames", [clip], ("every", "1"))).Files.Count, 3, 4);

        var gif = (await Run("video-to-gif", [clip], ("duration", "1"), ("width", "160"))).Files[0];
        Assert.Equal("GIF8", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(gif), 0, 4));

        var joined = await Probe((await Run("video-merger", [clip, (await Run("video-trim", [clip], ("end", "1"))).Files[0]])).Files[0]);
        Assert.InRange(joined.Duration, 3.8, 4.3);

        Assert.Contains("320 x 240", (await Run("video-inspector", [clip])).Text);
    }

    [Fact]
    public async Task Audio_edits()
    {
        if (FfmpegPath is null) return;
        var wav = Path.Combine(_dir, "tone.wav");
        Synth.WriteWav(wav, Synth.Tone("sine", 440, 2, 0.5));

        var mp3 = (await Run("audio-converter", [wav], ("format", "mp3"))).Files[0];
        Assert.Equal("tone.mp3", Path.GetFileName(mp3));
        Assert.InRange((await Probe(mp3)).Duration, 1.9, 2.2);

        Assert.InRange((await Probe((await Run("audio-trimmer", [wav], ("end", "1"))).Files[0])).Duration, 0.9, 1.1);
        Assert.InRange((await Probe((await Run("audio-tempo", [wav], ("percent", "200"))).Files[0])).Duration, 0.9, 1.1);
        Assert.InRange((await Probe((await Run("audio-pitch", [wav], ("semitones", "12"))).Files[0])).Duration, 1.9, 2.1);
        Assert.Equal(1, (await Probe((await Run("stereo-to-mono", [wav])).Files[0])).Channels);
        foreach (var id in new[] { "audio-volume", "audio-fade", "normalize-audio", "reverse-audio", "bass-booster", "remove-silence" })
            Assert.Single((await Run(id, [wav])).Files);

        var joined = (await Run("audio-joiner", [wav, mp3], ("format", "wav"))).Files[0];
        Assert.InRange((await Probe(joined)).Duration, 3.8, 4.3);

        foreach (var id in new[] { "audio-waveform", "audio-spectrogram" })
        {
            var png = (await Run(id, [wav])).Files[0];
            Assert.Equal(0x89, File.ReadAllBytes(png)[0]);
        }
        Assert.Contains("44100 Hz", (await Run("audio-inspector", [wav])).Text);
    }

    [Fact]
    public async Task Pictures_become_a_gif_and_a_slideshow()
    {
        if (FfmpegPath is null) return;
        var pics = new List<string>();
        foreach (var (name, w, h) in new[] { ("a.png", 100, 50), ("b.png", 60, 90) })
        {
            using var b = Img.New(w, h, SkiaSharp.SKColors.Red);
            var p = Path.Combine(_dir, name);
            File.WriteAllBytes(p, Img.Encode(b, "png", 100));
            pics.Add(p);
        }
        var gif = (await Run("gif-maker", pics, ("width", "100"))).Files[0];
        Assert.EndsWith("-animated.gif", gif);
        var video = await Probe((await Run("images-to-video", pics, ("delay", "1000"), ("width", "320"), ("height", "240"))).Files[0]);
        Assert.Equal((320, 240), (video.Width, video.Height));
        Assert.InRange(video.Duration, 1.8, 2.2);
    }
}
