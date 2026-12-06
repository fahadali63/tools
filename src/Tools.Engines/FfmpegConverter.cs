using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Engines.Infrastructure;

namespace Tools.Engines;

/// <summary>Audio and video conversion with FFmpeg, an optional engine the user installs from inside the app.</summary>
public sealed class FfmpegConverter(EngineStore? store) : IConverter
{
    public const string EngineId = "ffmpeg";
    private static readonly string[] Video = ["mp4", "mkv", "webm", "mov", "avi"];
    private static readonly string[] Audio = ["mp3", "wav", "flac", "m4a", "ogg"];

    public string Id => EngineId;
    public string DisplayName => "FFmpeg";

    public IReadOnlyList<ConversionEdge> Edges { get; } =
    [
        .. Video.SelectMany(a => Video.Where(b => b != a).Select(b => new ConversionEdge(a, b, 30))),
        .. Video.SelectMany(v => Audio.Select(a => new ConversionEdge(v, a, 20))), // pull the sound out
        .. Audio.SelectMany(a => Audio.Where(b => b != a).Select(b => new ConversionEdge(a, b, 10))),
    ];

    public EngineStatus GetStatus() =>
        store?.IsInstalled(EngineId) == true ? EngineStatus.Ready : new(false, "FFmpeg isn't installed. Add it in Settings.");

    public async Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken)
    {
        var exe = store?.ExecutablePath(EngineId) ?? throw new InvalidOperationException("FFmpeg isn't installed.");
        var result = await ProcessRunner.RunAsync(exe,
            ["-nostdin", "-hide_banner", "-y", "-i", step.InputPath, Audio.Contains(step.To) ? "-vn" : "-sn", step.OutputPath],
            cancellationToken: cancellationToken);
        if (result.ExitCode != 0 || !File.Exists(step.OutputPath))
            throw new InvalidDataException($"FFmpeg couldn't convert this file. {result.LastErrorLine}".Trim());
        return [step.OutputPath];
    }
}
