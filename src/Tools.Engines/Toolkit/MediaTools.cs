using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Core.Toolkit;
using Tools.Engines.Infrastructure;

namespace Tools.Engines.Toolkit;

/// <summary>What FFmpeg found in a file. Duration is in seconds; zero when unknown.</summary>
public sealed record MediaInfo(double Duration, bool HasVideo, bool HasAudio, int Width, int Height, double Fps, int SampleRate, int Channels, string Report);

/// <summary>Runs FFmpeg (and ffprobe when it sits beside it). The program is found when a tool runs, so installing FFmpeg needs no restart.</summary>
public sealed partial class Ffmpeg(Func<string?> locate)
{
    public string Exe => locate() is { } path && File.Exists(path)
        ? path
        : throw new ToolException("This tool needs FFmpeg. Add it in Settings: it's free and runs on this device.");

    public bool IsInstalled => locate() is { } path && File.Exists(path);

    /// <summary>Runs FFmpeg with <paramref name="args"/> (which name the output). Fails with FFmpeg's own last error line.</summary>
    public async Task RunAsync(IEnumerable<string> args, string? mustExist, CancellationToken ct)
    {
        var result = await ProcessRunner.RunAsync(Exe, ["-nostdin", "-hide_banner", .. WorkProgress.Current is null ? (string[])["-loglevel", "error"] : [], "-y", .. args], cancellationToken: ct);
        if (result.ExitCode == 0 && (mustExist is null || File.Exists(mustExist))) return;
        if (mustExist is not null) try { File.Delete(mustExist); } catch (IOException) { }
        throw new ToolException($"FFmpeg couldn't do this. {result.LastErrorLine}".Trim());
    }

    public async Task<MediaInfo> ProbeAsync(string file, CancellationToken ct)
    {
        var exe = Exe;
        var probe = Path.Combine(Path.GetDirectoryName(exe) ?? "", "ffprobe" + Path.GetExtension(exe));
        if (File.Exists(probe))
        {
            var r = await ProcessRunner.RunAsync(probe, ["-v", "error", "-print_format", "json", "-show_format", "-show_streams", file], cancellationToken: ct);
            if (r.ExitCode == 0)
                try { return FromJson(file, r.Output); } catch (JsonException) { }
        }
        var f = await ProcessRunner.RunAsync(exe, ["-nostdin", "-hide_banner", "-i", file], cancellationToken: ct);
        var info = FromText(file, f.Error);
        if (!info.HasAudio && !info.HasVideo) throw new ToolException($"{Path.GetFileName(file)} is not a sound or video file FFmpeg can read.");
        return info;
    }

    public static MediaInfo FromJson(string file, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var format = root.TryGetProperty("format", out var fm) ? fm : default;
        var duration = format.ValueKind == JsonValueKind.Object ? Num(format, "duration") : 0;
        var report = new List<string> { $"File: {Path.GetFileName(file)} ({Size(new FileInfo(file).Length)})" };
        if (format.ValueKind == JsonValueKind.Object)
        {
            var container = Str(format, "format_long_name");
            if (container.Length > 0) report.Add($"Container: {container}");
        }
        bool video = false, audio = false;
        int width = 0, height = 0, rate = 0, channels = 0;
        double fps = 0;
        if (root.TryGetProperty("streams", out var streams))
            foreach (var s in streams.EnumerateArray())
            {
                if (duration <= 0) duration = Math.Max(duration, Num(s, "duration"));
                var codec = Str(s, "codec_name");
                var kbps = Num(s, "bit_rate") / 1000;
                var bits = kbps > 0 ? FormattableString.Invariant($", {kbps:0} kb/s") : "";
                switch (Str(s, "codec_type"))
                {
                    case "video" when s.TryGetProperty("disposition", out var d) && Num(d, "attached_pic") == 1:
                        report.Add(FormattableString.Invariant($"Cover picture: {codec}, {Num(s, "width")} x {Num(s, "height")}"));
                        break;
                    case "video":
                        var w = (int)Num(s, "width");
                        var h = (int)Num(s, "height");
                        var r = Rate(Str(s, "avg_frame_rate")) is > 0 and var avg ? avg : Rate(Str(s, "r_frame_rate"));
                        if (!video) (width, height, fps) = (w, h, r);
                        video = true;
                        report.Add(FormattableString.Invariant($"Video: {codec}, {w} x {h}, {r:0.##} fps{bits}"));
                        break;
                    case "audio":
                        var sr = (int)Num(s, "sample_rate");
                        var ch = (int)Num(s, "channels");
                        if (!audio) (rate, channels) = (sr, ch);
                        audio = true;
                        var layout = Str(s, "channel_layout");
                        report.Add(FormattableString.Invariant($"Audio: {codec}, {sr} Hz, {ch} channel{(ch == 1 ? "" : "s")}{(layout.Length > 0 ? $" ({layout})" : "")}{bits}"));
                        break;
                    case "subtitle":
                        report.Add($"Subtitles: {codec}");
                        break;
                }
            }
        report.Insert(Math.Min(2, report.Count), $"Duration: {Hms(duration)}");
        if (format.ValueKind == JsonValueKind.Object && Num(format, "bit_rate") is > 0 and var total)
            report.Insert(Math.Min(3, report.Count), FormattableString.Invariant($"Bitrate: {total / 1000:0} kb/s"));
        if (format.ValueKind == JsonValueKind.Object && format.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Object)
            foreach (var t in tags.EnumerateObject().Where(t => t.Value.ValueKind == JsonValueKind.String && t.Name.ToLowerInvariant() is "title" or "artist" or "album" or "date" or "genre" or "comment"))
                report.Add($"{CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t.Name.ToLowerInvariant())}: {t.Value.GetString()}");
        return new MediaInfo(duration, video, audio, width, height, fps, rate, channels, string.Join("\n", report));
    }

    /// <summary>Reads what <c>ffmpeg -i</c> prints, for builds without ffprobe.</summary>
    public static MediaInfo FromText(string file, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).ToList();
        var duration = 0.0;
        if (DurationRegex().Match(text) is { Success: true } m)
            duration = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 3600 + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 60
                       + double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        bool video = false, audio = false;
        int width = 0, height = 0, rate = 0, channels = 0;
        double fps = 0;
        foreach (var l in lines.Where(l => l.StartsWith("Stream #", StringComparison.Ordinal)))
        {
            if (l.Contains(": Video:", StringComparison.Ordinal) && !l.Contains("(attached pic)", StringComparison.Ordinal) && !video)
            {
                video = true;
                if (SizeRegex().Match(l) is { Success: true } s)
                    (width, height) = (int.Parse(s.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(s.Groups[2].Value, CultureInfo.InvariantCulture));
                if (FpsRegex().Match(l) is { Success: true } f) fps = double.Parse(f.Groups[1].Value, CultureInfo.InvariantCulture);
            }
            else if (l.Contains(": Audio:", StringComparison.Ordinal) && !audio)
            {
                audio = true;
                if (HzRegex().Match(l) is { Success: true } h) rate = int.Parse(h.Groups[1].Value, CultureInfo.InvariantCulture);
                channels = l.Contains("mono", StringComparison.Ordinal) ? 1 : l.Contains("stereo", StringComparison.Ordinal) ? 2 : l.Contains("5.1", StringComparison.Ordinal) ? 6 : 2;
            }
        }
        var report = new List<string> { $"File: {Path.GetFileName(file)} ({Size(new FileInfo(file).Length)})", $"Duration: {Hms(duration)}" };
        report.AddRange(lines.Where(l => l.StartsWith("Stream #", StringComparison.Ordinal)).Select(l => l[(l.IndexOf(": ", StringComparison.Ordinal) + 2)..]));
        return new MediaInfo(duration, video, audio, width, height, fps, rate, channels, string.Join("\n", report));
    }

    private static double Num(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.Number => v.GetDouble(),
                JsonValueKind.String when double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
                _ => 0,
            }
            : 0;

    private static string Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static double Rate(string r) =>
        r.Split('/') is [var a, var b]
        && double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
        && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && y != 0
            ? x / y
            : 0;

    public static string Hms(double seconds) =>
        TimeSpan.FromSeconds(Math.Max(0, seconds)).ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => FormattableString.Invariant($"{bytes / 1024.0:0.#} KB"),
        < 1024L * 1024 * 1024 => FormattableString.Invariant($"{bytes / 1048576.0:0.#} MB"),
        _ => FormattableString.Invariant($"{bytes / 1073741824.0:0.##} GB"),
    };

    [GeneratedRegex(@"Duration: (\d+):(\d+):(\d+(?:\.\d+)?)")] private static partial Regex DurationRegex();
    [GeneratedRegex(@"\b(\d{2,5})x(\d{2,5})\b")] private static partial Regex SizeRegex();
    [GeneratedRegex(@"([\d.]+) fps")] private static partial Regex FpsRegex();
    [GeneratedRegex(@"(\d+) Hz")] private static partial Regex HzRegex();
}

/// <summary>
/// Audio and video tools. Everything except the sound generators runs FFmpeg, which the user installs from Settings;
/// without it the tools are still listed and say what to install.
/// </summary>
public static partial class MediaTools
{
    public const string AudioCategory = "Audio";
    public const string VideoCategory = "Video";

    public static readonly string[] AudioExtensions = ["mp3", "wav", "flac", "m4a", "aac", "ogg", "opus", "wma", "aiff"];
    public static readonly string[] VideoExtensions = ["mp4", "mkv", "webm", "mov", "avi", "m4v", "wmv", "flv", "mpg", "mpeg", "3gp", "ts", "gif"];
    private static readonly string[] PictureExtensions = ["png", "jpg", "jpeg", "webp", "bmp", "gif"];

    public static bool IsAudio(string ext) => AudioExtensions.Contains(ext);

    /// <summary>One file's plan: filters and options FFmpeg applies, and what to name the result.</summary>
    private sealed class Edit
    {
        public List<string> Before { get; } = [];
        public List<string> V { get; } = [];
        public List<string> A { get; } = [];
        public List<string> Args { get; } = [];
        public bool NoVideo { get; set; }
        public bool NoAudio { get; set; }
        public bool ReencodeVideo { get; set; }
        public int? Crf { get; set; }
        public int AudioKbps { get; set; } = 192;
        public string? Ext { get; set; }
    }

    private sealed record Job(string Input, MediaInfo Info, ToolArgs A)
    {
        public string Ext => ExtOf(Input);
        public int SampleRate => Info.SampleRate > 0 ? Info.SampleRate : 44100;

        public Job NeedsAudio() => Info.HasAudio ? this : throw new ToolException($"{Path.GetFileName(Input)} has no sound.");
        public Job NeedsVideo() => Info.HasVideo ? this : throw new ToolException($"{Path.GetFileName(Input)} has no picture.");
    }

    private static string ExtOf(string path) => Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    private static int Even(double v) => Math.Max(2, (int)Math.Round(v) / 2 * 2);

    public static IEnumerable<ITool> All(Func<string?> locateFfmpeg)
    {
        var ff = new Ffmpeg(locateFfmpeg);
        var start = new ToolParam("start", "Start (e.g. 1:05 or 65.5)", ParamType.Text, "0");
        var end = new ToolParam("end", "End (blank = to the end)");
        var factor = new ToolParam("factor", "Speed (0.5 = half, 2 = double)", ParamType.Number, "1.5", Min: 0.25, Max: 4);
        var bitrate = new ToolParam("bitrate", "Quality (kb/s, for MP3, M4A, OGG, Opus)", ParamType.Choice, "192", ["96", "128", "192", "256", "320"]);

        // AVIF: Skia reads it where the platform build includes the decoder; otherwise FFmpeg does.
        foreach (var to in new[] { "jpg", "png" })
            yield return new FileTool($"avif-to-{to}", $"AVIF to {to.ToUpperInvariant()}", ImageTools.Category, ToolInput.Files, async (r, a, ct) =>
            {
                var outputs = new List<string>();
                foreach (var file in r.InputFiles)
                {
                    var path = SecurityTools.Output(file, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(file)}.{to}");
                    try
                    {
                        using var source = Img.Load(file);
                        await File.WriteAllBytesAsync(path, Img.Encode(source, to, a.Int("quality")), ct);
                    }
                    catch (ToolException) when (ff.IsInstalled)
                    {
                        await ff.RunAsync(["-i", file, "-frames:v", "1", .. (to == "jpg" ? new[] { "-q:v", "2" } : []), path], path, ct);
                    }
                    outputs.Add(path);
                }
                return new ToolResult(null, outputs);
            }, new ToolParam("quality", "Quality", ParamType.Number, "90", Min: 1, Max: 100));

        // ---------- audio ----------
        foreach (var (id, category) in new[] { ("audio-trimmer", AudioCategory), ("video-trim", VideoCategory) })
            yield return Each(ff, id, category == AudioCategory ? "Trim audio" : "Trim video", category, "trimmed", j => Trim(j), start, end);

        yield return Each(ff, "audio-converter", "Convert audio", AudioCategory, "", j =>
        {
            var e = new Edit { Ext = j.NeedsAudio().A.Choice("format"), AudioKbps = j.A.Int("bitrate") };
            if (e.Ext == j.Ext) throw new ToolException($"This file is already {e.Ext.ToUpperInvariant()}.");
            return e;
        }, new ToolParam("format", "Convert to", ParamType.Choice, "mp3", ["mp3", "wav", "flac", "m4a", "ogg", "opus"]), bitrate);

        yield return Each(ff, "audio-volume", "Change volume", AudioCategory, "volume", j =>
        {
            var e = new Edit();
            e.A.Add($"volume={F(j.NeedsAudio().A.Number("percent") / 100)}");
            return e;
        }, new ToolParam("percent", "Volume (%)", ParamType.Number, "150", Min: 0, Max: 1000));

        yield return Each(ff, "audio-fade", "Fade in and out", AudioCategory, "faded", j =>
        {
            double fadeIn = j.NeedsAudio().A.Number("in"), fadeOut = j.A.Number("out");
            if (fadeIn + fadeOut <= 0) throw new ToolException("Set a fade-in or a fade-out length.");
            var e = new Edit();
            if (fadeIn > 0) e.A.Add($"afade=t=in:st=0:d={F(fadeIn)}");
            if (fadeOut > 0)
            {
                if (j.Info.Duration <= 0) throw new ToolException("The length of this file is unknown, so the fade-out can't be placed.");
                e.A.Add($"afade=t=out:st={F(Math.Max(0, j.Info.Duration - fadeOut))}:d={F(fadeOut)}");
            }
            return e;
        }, new ToolParam("in", "Fade in (seconds)", ParamType.Number, "2", Min: 0, Max: 600), new ToolParam("out", "Fade out (seconds)", ParamType.Number, "3", Min: 0, Max: 600));

        yield return Each(ff, "normalize-audio", "Normalize loudness", AudioCategory, "normalized", j =>
        {
            var e = new Edit();
            e.A.Add($"loudnorm=I={j.NeedsAudio().A.Choice("target")}:TP=-1.5:LRA=11");
            e.A.Add($"aresample={j.SampleRate}"); // loudnorm works at 192 kHz; go back to the file's own rate
            return e;
        }, new ToolParam("target", "Target loudness (LUFS: -14 music, -16 podcasts, -23 broadcast)", ParamType.Choice, "-16", ["-14", "-16", "-19", "-23"]));

        yield return Each(ff, "reverse-audio", "Reverse audio", AudioCategory, "reversed", j =>
        {
            var e = AudioOnly(j.NeedsAudio());
            e.A.Add("areverse");
            return e;
        });

        yield return Each(ff, "audio-speed", "Change audio speed", AudioCategory, "speed", j =>
        {
            var e = AudioOnly(j.NeedsAudio());
            var f = j.A.Number("factor");
            if (j.A.Bool("keepPitch")) e.A.AddRange(Atempo(f));
            else { e.A.Add($"asetrate={F(j.SampleRate * f)}"); e.A.Add($"aresample={j.SampleRate}"); }
            return e;
        }, factor, new ToolParam("keepPitch", "Keep the pitch", ParamType.Bool, "true"));

        yield return Each(ff, "audio-tempo", "Change tempo, keep pitch", AudioCategory, "tempo", j =>
        {
            var e = AudioOnly(j.NeedsAudio());
            e.A.AddRange(Atempo(j.A.Number("percent") / 100));
            return e;
        }, new ToolParam("percent", "Tempo (%)", ParamType.Number, "110", Min: 25, Max: 400));

        yield return Each(ff, "audio-pitch", "Change pitch, keep tempo", AudioCategory, "pitch", j =>
        {
            var semitones = j.NeedsAudio().A.Number("semitones");
            if (semitones == 0) throw new ToolException("Choose how many semitones to move.");
            var f = Math.Pow(2, semitones / 12);
            var e = new Edit();
            e.A.Add($"asetrate={F(j.SampleRate * f)}");
            e.A.Add($"aresample={j.SampleRate}");
            e.A.AddRange(Atempo(1 / f));
            return e;
        }, new ToolParam("semitones", "Semitones (+ higher, - lower)", ParamType.Number, "2", Min: -24, Max: 24));

        yield return Each(ff, "remove-silence", "Remove silence", AudioCategory, "no-silence", j =>
        {
            var e = AudioOnly(j.NeedsAudio());
            var db = F(j.A.Number("threshold"));
            e.A.Add($"silenceremove=start_periods=1:start_threshold={db}dB:stop_periods=-1:stop_duration={F(j.A.Number("pause"))}:stop_threshold={db}dB");
            return e;
        }, new ToolParam("threshold", "Quieter than (dB) counts as silence", ParamType.Number, "-40", Min: -90, Max: -10),
           new ToolParam("pause", "Keep pauses shorter than (seconds)", ParamType.Number, "0.5", Min: 0.05, Max: 30));

        yield return Each(ff, "stereo-to-mono", "Stereo to mono", AudioCategory, "mono", j =>
        {
            var e = new Edit();
            e.A.Add("aformat=channel_layouts=mono");
            j.NeedsAudio();
            return e;
        });

        yield return Each(ff, "bass-booster", "Bass booster", AudioCategory, "bass", j =>
        {
            var e = new Edit();
            e.A.Add($"bass=g={F(j.NeedsAudio().A.Number("gain"))}");
            return e;
        }, new ToolParam("gain", "Boost (dB)", ParamType.Number, "8", Min: 1, Max: 24));

        yield return Each(ff, "vocal-remover", "Vocal remover (centre cancel)", AudioCategory, "instrumental", j =>
        {
            if (j.NeedsAudio().Info.Channels < 2) throw new ToolException("This needs a stereo recording: in mono the voice and music can't be told apart.");
            var e = new Edit();
            e.A.Add("pan=stereo|c0=c0-c1|c1=c1-c0");
            return e;
        });

        yield return new FileTool("audio-joiner", "Join audio files", AudioCategory, ToolInput.Files, (r, a, ct) => JoinAudio(ff, r, a, ct),
            new ToolParam("format", "Save as", ParamType.Choice, "mp3", ["mp3", "wav", "flac", "m4a", "ogg"]), bitrate);

        yield return Picture(ff, "audio-waveform", "Waveform picture", "waveform", (j, w, h, color) =>
            $"showwavespic=s={w}x{h}:colors={color}", "#3B82F6");
        yield return Picture(ff, "audio-spectrogram", "Spectrogram picture", "spectrogram", (j, w, h, _) =>
            $"showspectrumpic=s={w}x{h}:legend=1", null);
        yield return Inspect(ff, "audio-inspector", "Audio inspector", AudioCategory);

        // Sounds from nothing: no FFmpeg needed.
        var volume = new ToolParam("volume", "Volume (%)", ParamType.Number, "50", Min: 1, Max: 100);
        var seconds = new ToolParam("duration", "Length (seconds)", ParamType.Number, "3", Min: 0.1, Max: 300);
        yield return new SoundTool("tone-generator", "Tone generator", a =>
        {
            var wave = a.Choice("wave");
            var hz = a.Number("frequency");
            return ($"tone-{wave}-{F(hz)}hz", Synth.Tone(wave, hz, a.Number("duration"), a.Number("volume") / 100), null);
        }, new ToolParam("wave", "Wave", ParamType.Choice, "sine", ["sine", "square", "sawtooth", "triangle"]),
           new ToolParam("frequency", "Frequency (Hz)", ParamType.Number, "440", Min: 20, Max: 20000), seconds, volume);
        yield return new SoundTool("frequency-sweep", "Frequency sweep", a =>
            ($"sweep-{F(a.Number("from"))}-{F(a.Number("to"))}hz", Synth.Sweep(a.Number("from"), a.Number("to"), a.Number("duration"), a.Number("volume") / 100, a.Bool("logarithmic")), null),
            new ToolParam("from", "From (Hz)", ParamType.Number, "20", Min: 20, Max: 20000), new ToolParam("to", "To (Hz)", ParamType.Number, "20000", Min: 20, Max: 20000),
            seconds with { Default = "10" }, new ToolParam("logarithmic", "Even by octave", ParamType.Bool, "true"), volume);
        yield return new SoundTool("dtmf-generator", "DTMF (phone keypad) tones", a =>
            ("dtmf", Synth.Dtmf(a.Text("digits"), a.Int("tone"), a.Int("gap"), a.Number("volume") / 100), null),
            new ToolParam("digits", "Digits (0-9 * # A-D, space = pause)", ParamType.Text, "0123456789*#"),
            new ToolParam("tone", "Tone length (ms)", ParamType.Number, "150", Min: 40, Max: 2000), new ToolParam("gap", "Gap (ms)", ParamType.Number, "100", Min: 0, Max: 2000), volume);
        yield return new SoundTool("binaural-beats", "Binaural beats", a =>
        {
            var (left, right) = Synth.Binaural(a.Number("base"), a.Number("beat"), a.Number("duration"), a.Number("volume") / 100);
            return ($"binaural-{F(a.Number("beat"))}hz", left, right);
        }, new ToolParam("base", "Carrier tone (Hz)", ParamType.Number, "200", Min: 40, Max: 1500),
           new ToolParam("beat", "Beat (Hz: 2 delta, 6 theta, 10 alpha, 20 beta)", ParamType.Number, "10", Min: 0.5, Max: 40), seconds with { Default = "60" }, volume);
        yield return new SoundTool("noise-generator", "Noise generator", a =>
            ($"{a.Choice("color")}-noise", Synth.Noise(a.Choice("color"), a.Number("duration"), a.Number("volume") / 100), null),
            new ToolParam("color", "Noise", ParamType.Choice, "white", ["white", "pink", "brown"]), seconds with { Default = "30" }, volume);

        // ---------- video ----------
        yield return Each(ff, "video-converter", "Convert video", VideoCategory, "", j =>
        {
            var e = new Edit { Ext = j.NeedsVideo().A.Choice("format"), ReencodeVideo = true };
            if (e.Ext == j.Ext) throw new ToolException($"This file is already {e.Ext.ToUpperInvariant()}.");
            return e;
        }, new ToolParam("format", "Convert to", ParamType.Choice, "mp4", ["mp4", "webm", "mkv", "mov", "avi"]));

        yield return Each(ff, "video-compress", "Compress video", VideoCategory, "compressed", j =>
        {
            var e = new Edit { Crf = j.NeedsVideo().A.Choice("level") switch { "light" => 24, "strong" => 29, _ => 34 }, ReencodeVideo = true, AudioKbps = 128 };
            e.Ext = j.Ext == "webm" ? "webm" : "mp4";
            if (j.A.Choice("maxHeight") is var mh && mh != "keep" && j.Info.Height > int.Parse(mh, CultureInfo.InvariantCulture)) e.V.Add($"scale=-2:{mh}");
            return e;
        }, new ToolParam("level", "Level", ParamType.Choice, "light", ["light", "strong", "extreme"]),
           new ToolParam("maxHeight", "Largest height", ParamType.Choice, "keep", ["keep", "1080", "720", "480", "360"]));

        yield return Each(ff, "video-speed", "Change video speed", VideoCategory, "speed", j =>
        {
            var f = j.NeedsVideo().A.Number("factor");
            var e = new Edit();
            e.V.Add($"setpts=PTS/{F(f)}");
            if (j.Info.HasAudio) e.A.AddRange(Atempo(f));
            return e;
        }, factor);

        yield return Each(ff, "video-crop", "Crop video", VideoCategory, "cropped", j =>
        {
            var (w, h) = (j.NeedsVideo().Info.Width, j.Info.Height);
            if (w <= 0 || h <= 0) throw new ToolException("The size of this video is unknown.");
            double cw, ch;
            if (j.A.Choice("aspect") is var aspect && aspect != "custom")
            {
                var p = aspect.Split(':');
                var ratio = double.Parse(p[0], CultureInfo.InvariantCulture) / double.Parse(p[1], CultureInfo.InvariantCulture);
                (cw, ch) = w / (double)h > ratio ? (h * ratio, (double)h) : ((double)w, w / ratio);
            }
            else
            {
                cw = j.A.Number("width") is > 0 and var cwv ? cwv : w;
                ch = j.A.Number("height") is > 0 and var chv ? chv : h;
            }
            var (ew, eh) = (Math.Min(Even(cw), w / 2 * 2), Math.Min(Even(ch), h / 2 * 2));
            var x = j.A.Text("x").Trim().Length == 0 ? (w - ew) / 2 : j.A.Int("x");
            var y = j.A.Text("y").Trim().Length == 0 ? (h - eh) / 2 : j.A.Int("y");
            if (x < 0 || y < 0 || x + ew > w || y + eh > h) throw new ToolException($"That area doesn't fit inside the {w} x {h} video.");
            var e = new Edit();
            e.V.Add($"crop={ew}:{eh}:{x}:{y}");
            return e;
        }, new ToolParam("aspect", "Shape", ParamType.Choice, "custom", ["custom", "1:1", "9:16", "16:9", "4:5", "4:3"]),
           new ToolParam("width", "Width (px)", ParamType.Number, "0", Min: 0), new ToolParam("height", "Height (px)", ParamType.Number, "0", Min: 0),
           new ToolParam("x", "Left (px, blank = centre)"), new ToolParam("y", "Top (px, blank = centre)"));

        yield return Each(ff, "video-resize", "Resize video", VideoCategory, "resized", j =>
        {
            var (w, h) = (j.NeedsVideo().Info.Width, j.Info.Height);
            double tw = j.A.Number("width"), th = j.A.Number("height"), pct = j.A.Number("percent");
            if (pct > 0) (tw, th) = (w * pct / 100, h * pct / 100);
            else if (tw > 0 && th <= 0) th = h * tw / Math.Max(1, w);
            else if (th > 0 && tw <= 0) tw = w * th / Math.Max(1, h);
            else if (tw <= 0) throw new ToolException("Type a width, a height or a percentage.");
            var e = new Edit();
            e.V.Add($"scale={Even(tw)}:{Even(th)}");
            return e;
        }, new ToolParam("width", "Width (px)", ParamType.Number, "1280", Min: 0, Max: 7680), new ToolParam("height", "Height (px, 0 = keep shape)", ParamType.Number, "0", Min: 0, Max: 4320),
           new ToolParam("percent", "Or percent", ParamType.Number, "0", Min: 0, Max: 400));

        yield return Each(ff, "video-rotate", "Rotate video", VideoCategory, "rotated", j =>
        {
            var e = new Edit();
            e.V.Add(j.NeedsVideo().A.Choice("degrees") switch { "90" => "transpose=1", "180" => "transpose=1,transpose=1", _ => "transpose=2" });
            return e;
        }, new ToolParam("degrees", "Degrees (clockwise)", ParamType.Choice, "90", ["90", "180", "270"]));

        yield return Each(ff, "video-flip", "Flip video", VideoCategory, "flipped", j =>
        {
            var e = new Edit();
            e.V.Add(j.NeedsVideo().A.Choice("direction") switch { "horizontal" => "hflip", "vertical" => "vflip", _ => "hflip,vflip" });
            return e;
        }, new ToolParam("direction", "Flip", ParamType.Choice, "horizontal", ["horizontal", "vertical", "both"]));

        yield return Each(ff, "mute-video", "Mute video", VideoCategory, "muted", j => new Edit { NoAudio = j.NeedsVideo() is not null });

        yield return Each(ff, "extract-audio", "Extract audio", VideoCategory, "", j => new Edit { Ext = j.NeedsAudio().A.Choice("format"), AudioKbps = j.A.Int("bitrate") },
            new ToolParam("format", "Save as", ParamType.Choice, "mp3", ["mp3", "m4a", "wav", "flac", "ogg"]), bitrate);

        yield return Each(ff, "gif-to-mp4", "GIF to MP4", VideoCategory, "", j => new Edit { Ext = "mp4", NoAudio = true, ReencodeVideo = j.NeedsVideo() is not null });

        yield return new FileTool("video-to-gif", "Video to GIF", VideoCategory, ToolInput.Files, (r, a, ct) => ToGif(ff, r, a, ct),
            start, new ToolParam("duration", "Length (seconds)", ParamType.Number, "5", Min: 0.5, Max: 60),
            new ToolParam("fps", "Frames per second", ParamType.Number, "12", Min: 1, Max: 30), new ToolParam("width", "Width (px, 0 = keep)", ParamType.Number, "480", Min: 0, Max: 1920));

        yield return new FileTool("gif-maker", "GIF maker (from pictures)", VideoCategory, ToolInput.Files, (r, a, ct) => FromPictures(ff, r, a, gif: true, ct),
            new ToolParam("delay", "Time per picture (ms)", ParamType.Number, "500", Min: 20, Max: 10000),
            new ToolParam("width", "Width (px)", ParamType.Number, "480", Min: 16, Max: 1920), new ToolParam("height", "Height (px, 0 = from the first picture)", ParamType.Number, "0", Min: 0, Max: 1920),
            new ToolParam("loop", "Loop forever", ParamType.Bool, "true"));

        yield return new FileTool("images-to-video", "Pictures to video (slideshow)", VideoCategory, ToolInput.Files, (r, a, ct) => FromPictures(ff, r, a, gif: false, ct),
            new ToolParam("delay", "Time per picture (ms)", ParamType.Number, "2000", Min: 100, Max: 60000),
            new ToolParam("width", "Width (px)", ParamType.Number, "1280", Min: 16, Max: 3840), new ToolParam("height", "Height (px, 0 = from the first picture)", ParamType.Number, "720", Min: 0, Max: 2160));

        yield return new FileTool("video-frames", "Video to frames", VideoCategory, ToolInput.File, (r, a, ct) => Frames(ff, r, a, ct),
            new ToolParam("every", "One frame every (seconds)", ParamType.Number, "1", Min: 0.04, Max: 3600),
            new ToolParam("format", "Format", ParamType.Choice, "png", ["png", "jpg"]), new ToolParam("max", "At most", ParamType.Number, "300", Min: 1, Max: 5000));

        yield return new FileTool("video-thumbnails", "Video thumbnails", VideoCategory, ToolInput.File, (r, a, ct) => Thumbnails(ff, r, a, ct),
            new ToolParam("count", "How many", ParamType.Number, "6", Min: 1, Max: 60), new ToolParam("width", "Width (px, 0 = keep)", ParamType.Number, "640", Min: 0, Max: 3840));

        yield return new FileTool("video-merger", "Join videos", VideoCategory, ToolInput.Files, (r, _, ct) => JoinVideo(ff, r, ct));
        yield return new FileTool("add-audio-to-video", "Add music to video", VideoCategory, ToolInput.Files, (r, a, ct) => AddAudio(ff, r, a, ct),
            new ToolParam("shortest", "Stop when the shorter one ends", ParamType.Bool, "true"));
        yield return Inspect(ff, "video-inspector", "Video inspector", VideoCategory);
    }

    // ---------- plans ----------

    private static Edit Trim(Job j)
    {
        var s = Time(j.A.Text("start"), "start");
        var e = new Edit { ReencodeVideo = true };
        if (j.Info.Duration > 0 && s >= j.Info.Duration) throw new ToolException($"The start is past the end ({Ffmpeg.Hms(j.Info.Duration)}).");
        if (s > 0) e.Args.AddRange(["-ss", F(s)]);
        if (j.A.Text("end").Trim().Length > 0)
        {
            var t = Time(j.A.Text("end"), "end");
            if (t <= s) throw new ToolException("The end must come after the start.");
            e.Args.AddRange(["-t", F(t - s)]);
        }
        else if (s == 0) throw new ToolException("Set a start or an end.");
        return e;
    }

    /// <summary>Changing timing on sound alone would leave the picture out of step, so a video's sound is saved on its own.</summary>
    private static Edit AudioOnly(Job j) =>
        j.Info.HasVideo && !IsAudio(j.Ext) ? new Edit { NoVideo = true, Ext = "m4a" } : new Edit();

    /// <summary>atempo takes 0.5 to 2 in older FFmpeg builds, so bigger changes are chained.</summary>
    private static IEnumerable<string> Atempo(double f)
    {
        var parts = new List<string>();
        while (f > 2) { parts.Add("atempo=2"); f /= 2; }
        while (f < 0.5) { parts.Add("atempo=0.5"); f /= 0.5; }
        parts.Add($"atempo={F(f)}");
        return parts;
    }

    /// <summary>Reads "90", "1:30", "01:02:03.5" as seconds.</summary>
    public static double Time(string text, string what = "time")
    {
        var parts = text.Trim().Split(':');
        double total = 0;
        foreach (var p in parts)
        {
            if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v < 0)
                throw new ToolException($"The {what} \"{text}\" isn't a time. Use seconds or m:ss.");
            total = total * 60 + v;
        }
        return parts.Length > 3 ? throw new ToolException($"The {what} \"{text}\" isn't a time.") : total;
    }

    // ---------- running ----------

    private static FileTool Each(Ffmpeg ff, string id, string name, string category, string suffix, Func<Job, Edit> plan, params ToolParam[] ps) =>
        new(id, name, category, ToolInput.Files, async (r, a, ct) =>
        {
            var outputs = new List<string>();
            foreach (var input in r.InputFiles)
            {
                ct.ThrowIfCancellationRequested();
                var info = await ff.ProbeAsync(input, ct);
                var job = new Job(input, info, a);
                var e = plan(job);
                var ext = e.Ext ?? (job.Ext.Length > 0 ? job.Ext : "mp4");
                var baseName = Path.GetFileNameWithoutExtension(input);
                var output = SecurityTools.Output(input, r.OutputFolder, $"{(suffix.Length == 0 ? baseName : $"{baseName}-{suffix}")}.{ext}");
                await ff.RunAsync(Compose(job, e, ext, output), output, ct);
                outputs.Add(output);
            }
            return new ToolResult(null, outputs);
        }, ps);

    private static List<string> Compose(Job j, Edit e, string ext, string output)
    {
        var args = new List<string>(e.Before) { "-i", j.Input, "-sn", "-map_metadata", "0" };
        var sameContainer = ext == j.Ext;
        var video = j.Info.HasVideo && !IsAudio(ext) && !e.NoVideo;
        var audio = j.Info.HasAudio && !e.NoAudio;

        if (!video) args.Add("-vn");
        else if (e.V.Count == 0 && !e.ReencodeVideo && sameContainer) args.AddRange(["-c:v", "copy"]);
        else
        {
            var (codec, even) = VideoCodec(ext, e.Crf);
            var filters = e.V.ToList();
            if (even) filters.Add("scale=trunc(iw/2)*2:trunc(ih/2)*2");
            if (filters.Count > 0) args.AddRange(["-vf", string.Join(",", filters)]);
            args.AddRange(codec);
        }

        if (!audio) args.Add("-an");
        else if (e.A.Count == 0 && sameContainer && e.Crf is null) args.AddRange(["-c:a", "copy"]);
        else
        {
            if (e.A.Count > 0) args.AddRange(["-af", string.Join(",", e.A)]);
            args.AddRange(AudioCodec(ext, e.AudioKbps));
        }
        args.AddRange(e.Args);
        args.Add(output);
        return args;
    }

    private static (string[] Args, bool Even) VideoCodec(string ext, int? crf) => ext switch
    {
        "mp4" or "m4v" or "mov" => (["-c:v", "libx264", "-preset", "medium", "-crf", (crf ?? 20).ToString(CultureInfo.InvariantCulture), "-pix_fmt", "yuv420p", "-movflags", "+faststart"], true),
        "mkv" => (["-c:v", "libx264", "-preset", "medium", "-crf", (crf ?? 20).ToString(CultureInfo.InvariantCulture), "-pix_fmt", "yuv420p"], true),
        "webm" => (["-c:v", "libvpx-vp9", "-crf", ((crf ?? 20) + 12).ToString(CultureInfo.InvariantCulture), "-b:v", "0", "-row-mt", "1", "-pix_fmt", "yuv420p"], true),
        "avi" => (["-c:v", "mpeg4", "-q:v", crf is { } c ? Math.Clamp((c - 18) / 3, 2, 31).ToString(CultureInfo.InvariantCulture) : "4"], true),
        _ => ([], false),
    };

    private static string[] AudioCodec(string ext, int kbps)
    {
        var b = $"{kbps}k";
        return ext switch
        {
            "mp3" or "avi" => ["-c:a", "libmp3lame", "-b:a", b],
            "m4a" or "aac" or "mp4" or "m4v" or "mov" or "mkv" or "3gp" => ["-c:a", "aac", "-b:a", b],
            "ogg" => ["-c:a", "libvorbis", "-b:a", b],
            "opus" or "webm" => ["-c:a", "libopus", "-b:a", b],
            "flac" => ["-c:a", "flac"],
            "wav" => ["-c:a", "pcm_s16le"],
            _ => [],
        };
    }

    private static FileTool Inspect(Ffmpeg ff, string id, string name, string category) =>
        new(id, name, category, ToolInput.Files, async (r, _, ct) =>
        {
            var reports = new List<string>();
            foreach (var f in r.InputFiles) reports.Add((await ff.ProbeAsync(f, ct)).Report);
            return ToolResult.OfText(string.Join("\n\n", reports));
        });

    private static FileTool Picture(Ffmpeg ff, string id, string name, string suffix, Func<Job, int, int, string, string> filter, string? defaultColor)
    {
        ToolParam[] ps = defaultColor is null
            ? [new("width", "Width (px)", ParamType.Number, "1200", Min: 64, Max: 8000), new("height", "Height (px)", ParamType.Number, "600", Min: 32, Max: 4000)]
            : [new("width", "Width (px)", ParamType.Number, "1200", Min: 64, Max: 8000), new("height", "Height (px)", ParamType.Number, "240", Min: 32, Max: 4000), new("color", "Colour", ParamType.Text, defaultColor)];
        return new FileTool(id, name, AudioCategory, ToolInput.Files, async (r, a, ct) =>
        {
            var outputs = new List<string>();
            foreach (var input in r.InputFiles)
            {
                var job = new Job(input, await ff.ProbeAsync(input, ct), a).NeedsAudio();
                var color = a.Text("color", "#3B82F6").Trim();
                if (defaultColor is not null && !HexColor().IsMatch(color)) throw new ToolException("Write the colour as #RRGGBB.");
                var output = SecurityTools.Output(input, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(input)}-{suffix}.png");
                await ff.RunAsync(["-i", input, "-filter_complex", filter(job, a.Int("width"), a.Int("height"), color.Replace("#", "0x")), "-frames:v", "1", output], output, ct);
                outputs.Add(output);
            }
            return new ToolResult(null, outputs);
        }, ps);
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")] private static partial Regex HexColor();

    private static async Task<ToolResult> JoinAudio(Ffmpeg ff, ToolRequest r, ToolArgs a, CancellationToken ct)
    {
        if (r.InputFiles.Count < 2) throw new ToolException("Add two or more files.");
        foreach (var f in r.InputFiles) new Job(f, await ff.ProbeAsync(f, ct), a).NeedsAudio();
        var args = new List<string>();
        var graph = new StringBuilder();
        for (var i = 0; i < r.InputFiles.Count; i++)
        {
            args.AddRange(["-i", r.InputFiles[i]]);
            graph.Append(CultureInfo.InvariantCulture, $"[{i}:a:0]aresample=44100,aformat=sample_fmts=fltp:channel_layouts=stereo[a{i}];");
        }
        for (var i = 0; i < r.InputFiles.Count; i++) graph.Append(CultureInfo.InvariantCulture, $"[a{i}]");
        graph.Append(CultureInfo.InvariantCulture, $"concat=n={r.InputFiles.Count}:v=0:a=1[out]");
        var ext = a.Choice("format");
        var output = SecurityTools.Output(r.InputFiles[0], r.OutputFolder, $"{Path.GetFileNameWithoutExtension(r.InputFiles[0])}-joined.{ext}");
        await ff.RunAsync([.. args, "-filter_complex", graph.ToString(), "-map", "[out]", .. AudioCodec(ext, a.Int("bitrate")), output], output, ct);
        return ToolResult.OfFiles(output);
    }

    private static async Task<ToolResult> JoinVideo(Ffmpeg ff, ToolRequest r, CancellationToken ct)
    {
        if (r.InputFiles.Count < 2) throw new ToolException("Add two or more videos.");
        var infos = new List<MediaInfo>();
        foreach (var f in r.InputFiles) infos.Add(new Job(f, await ff.ProbeAsync(f, ct), new ToolArgs([], null)).NeedsVideo().Info);
        int w = Even(infos[0].Width), h = Even(infos[0].Height);
        var anyAudio = infos.Any(i => i.HasAudio);
        var args = new List<string>();
        var graph = new StringBuilder();
        for (var i = 0; i < infos.Count; i++)
        {
            args.AddRange(["-i", r.InputFiles[i]]);
            graph.Append(CultureInfo.InvariantCulture, $"[{i}:v:0]scale={w}:{h}:force_original_aspect_ratio=decrease,pad={w}:{h}:(ow-iw)/2:(oh-ih)/2,setsar=1,fps=30,format=yuv420p[v{i}];");
            if (!anyAudio) continue;
            graph.Append(infos[i].HasAudio
                ? FormattableString.Invariant($"[{i}:a:0]aresample=48000,aformat=sample_fmts=fltp:channel_layouts=stereo[a{i}];")
                : FormattableString.Invariant($"anullsrc=r=48000:cl=stereo,atrim=duration={F(Math.Max(0.1, infos[i].Duration))}[a{i}];"));
        }
        for (var i = 0; i < infos.Count; i++) graph.Append(anyAudio ? $"[v{i}][a{i}]" : $"[v{i}]");
        graph.Append(CultureInfo.InvariantCulture, $"concat=n={infos.Count}:v=1:a={(anyAudio ? 1 : 0)}[v]{(anyAudio ? "[a]" : "")}");
        var output = SecurityTools.Output(r.InputFiles[0], r.OutputFolder, $"{Path.GetFileNameWithoutExtension(r.InputFiles[0])}-joined.mp4");
        List<string> map = anyAudio ? ["-map", "[v]", "-map", "[a]", .. AudioCodec("mp4", 192)] : ["-map", "[v]"];
        await ff.RunAsync([.. args, "-filter_complex", graph.ToString(), .. map, .. VideoCodec("mp4", null).Args, output], output, ct);
        return ToolResult.OfFiles(output);
    }

    private static async Task<ToolResult> AddAudio(Ffmpeg ff, ToolRequest r, ToolArgs a, CancellationToken ct)
    {
        if (r.InputFiles.Count != 2) throw new ToolException("Add one video and one sound file.");
        var probes = new List<(string File, MediaInfo Info)>();
        foreach (var f in r.InputFiles) probes.Add((f, await ff.ProbeAsync(f, ct)));
        var video = probes.FirstOrDefault(p => p.Info.HasVideo && !IsAudio(ExtOf(p.File)));
        var sound = probes.FirstOrDefault(p => p.File != video.File && p.Info.HasAudio);
        if (video.File is null || sound.File is null) throw new ToolException("Add one video and one sound file.");
        var ext = ExtOf(video.File) is "mp4" or "mov" or "mkv" or "webm" or "m4v" ? ExtOf(video.File) : "mp4";
        var output = SecurityTools.Output(video.File, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(video.File)}-with-audio.{ext}");
        List<string> args = ["-i", video.File, "-i", sound.File, "-map", "0:v:0", "-map", "1:a:0", "-c:v", "copy", .. AudioCodec(ext, 192)];
        if (a.Bool("shortest")) args.Add("-shortest");
        await ff.RunAsync([.. args, output], output, ct);
        return ToolResult.OfFiles(output);
    }

    private static async Task<ToolResult> ToGif(Ffmpeg ff, ToolRequest r, ToolArgs a, CancellationToken ct)
    {
        var outputs = new List<string>();
        foreach (var input in r.InputFiles)
        {
            var job = new Job(input, await ff.ProbeAsync(input, ct), a).NeedsVideo();
            var s = Time(a.Text("start"), "start");
            if (job.Info.Duration > 0 && s >= job.Info.Duration) throw new ToolException($"The start is past the end ({Ffmpeg.Hms(job.Info.Duration)}).");
            var width = a.Int("width");
            var scale = width > 0 && (job.Info.Width == 0 || width < job.Info.Width) ? $",scale={width}:-1:flags=lanczos" : "";
            var output = SecurityTools.Output(input, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(input)}.gif");
            await ff.RunAsync(["-ss", F(s), "-t", F(a.Number("duration")), "-i", input,
                "-filter_complex", $"fps={F(a.Number("fps"))}{scale},split[a][b];[a]palettegen=stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=5",
                "-loop", "0", output], output, ct);
            outputs.Add(output);
        }
        return new ToolResult(null, outputs);
    }

    /// <summary>Pictures of any size become same-size frames (fitted, centred on white), then a GIF or an MP4.</summary>
    private static async Task<ToolResult> FromPictures(Ffmpeg ff, ToolRequest r, ToolArgs a, bool gif, CancellationToken ct)
    {
        var pictures = r.InputFiles.Where(f => PictureExtensions.Contains(ExtOf(f))).ToList();
        if (pictures.Count == 0) throw new ToolException("Add some pictures (PNG, JPG, WebP, BMP).");
        _ = ff.Exe; // say "install FFmpeg" before the work, not after
        var frames = Directory.CreateTempSubdirectory("tools-frames").FullName;
        try
        {
            int w = a.Int("width"), h = a.Int("height");
            var count = 0;
            await Task.Run(() =>
            {
                foreach (var file in pictures)
                {
                    ct.ThrowIfCancellationRequested();
                    using var b = Img.Load(file);
                    if (h <= 0) h = (int)Math.Round(w * b.Height / (double)b.Width);
                    if (!gif) (w, h) = (Even(w), Even(h));
                    using var frame = Img.Pad(b, w, h, SKColors.White);
                    File.WriteAllBytes(Path.Combine(frames, $"f{count++:D5}.png"), Img.Encode(frame, "png", 100));
                }
            }, ct);
            var delay = a.Number("delay") / 1000;
            var pattern = Path.Combine(frames, "f%05d.png");
            var baseName = Path.GetFileNameWithoutExtension(pictures[0]);
            if (gif)
            {
                var output = SecurityTools.Output(pictures[0], r.OutputFolder, $"{baseName}-animated.gif");
                await ff.RunAsync(["-framerate", F(1 / delay), "-i", pattern, "-filter_complex", "split[a][b];[a]palettegen[p];[b][p]paletteuse",
                    "-loop", a.Bool("loop", true) ? "0" : "-1", output], output, ct);
                return ToolResult.OfFiles(output);
            }
            else
            {
                var output = SecurityTools.Output(pictures[0], r.OutputFolder, $"{baseName}-slideshow.mp4");
                await ff.RunAsync(["-framerate", F(1 / delay), "-i", pattern, "-vf", "fps=30,format=yuv420p", "-t", F(delay * count),
                    "-c:v", "libx264", "-preset", "medium", "-crf", "20", "-movflags", "+faststart", output], output, ct);
                return ToolResult.OfFiles(output);
            }
        }
        finally
        {
            try { Directory.Delete(frames, true); } catch (IOException) { }
        }
    }

    private static async Task<ToolResult> Frames(Ffmpeg ff, ToolRequest r, ToolArgs a, CancellationToken ct)
    {
        var input = r.InputFiles[0];
        new Job(input, await ff.ProbeAsync(input, ct), a).NeedsVideo();
        var dir = OutputPathResolver.Named(input, $"{Path.GetFileNameWithoutExtension(input)}-frames", "", r.OutputFolder);
        Directory.CreateDirectory(dir);
        var ext = a.Choice("format");
        List<string> args = ["-i", input, "-vf", $"fps=1/{F(a.Number("every"))}", "-frames:v", a.Int("max").ToString(CultureInfo.InvariantCulture)];
        if (ext == "jpg") args.AddRange(["-q:v", "3"]);
        await ff.RunAsync([.. args, Path.Combine(dir, $"frame-%04d.{ext}")], null, ct);
        var files = Directory.GetFiles(dir, $"*.{ext}").Order(StringComparer.Ordinal).ToList();
        if (files.Count == 0) throw new ToolException("No frames came out of this video.");
        return new ToolResult(null, files);
    }

    private static async Task<ToolResult> Thumbnails(Ffmpeg ff, ToolRequest r, ToolArgs a, CancellationToken ct)
    {
        var input = r.InputFiles[0];
        var info = new Job(input, await ff.ProbeAsync(input, ct), a).NeedsVideo().Info;
        var count = a.Int("count");
        var width = a.Int("width");
        var outputs = new List<string>();
        for (var i = 0; i < count; i++)
        {
            var t = info.Duration > 0 ? info.Duration * (i + 0.5) / count : i;
            var output = SecurityTools.Output(input, r.OutputFolder, $"{Path.GetFileNameWithoutExtension(input)}-thumb-{i + 1:D2}.jpg");
            List<string> args = ["-ss", F(t), "-i", input, "-frames:v", "1", "-q:v", "3"];
            if (width > 0) args.AddRange(["-vf", $"scale={width}:-2"]);
            await ff.RunAsync([.. args, output], output, ct);
            outputs.Add(output);
        }
        return new ToolResult(null, outputs);
    }
}

/// <summary>A tool that makes a WAV file from its settings alone (tones, noise). Needs a folder to save into.</summary>
public sealed class SoundTool(string id, string name, Func<ToolArgs, (string Name, float[] Left, float[]? Right)> make, params ToolParam[] parameters) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => MediaTools.AudioCategory;
    public ToolInput Input => ToolInput.None;
    public IReadOnlyList<ToolParam> Params => parameters;

    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default)
    {
        var folder = request.OutputFolder ?? throw new ToolException("Choose a folder to save into.");
        var args = new ToolArgs(parameters, request.Values);
        return Task.Run(() =>
        {
            var (fileName, left, right) = make(args);
            Directory.CreateDirectory(folder);
            var path = OutputPathResolver.Named(Path.Combine(folder, "x"), fileName, "wav", folder);
            Synth.WriteWav(path, left, right);
            return ToolResult.OfFiles(path);
        }, cancellationToken);
    }
}
