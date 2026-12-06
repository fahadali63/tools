using System.Diagnostics;
using Tools.Core.Conversion;
using Tools.Core.Engines;

namespace Tools.Engines;

/// <summary>Audio and video conversion with FFmpeg, which is an optional engine the user installs from inside the app.</summary>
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
        var info = new ProcessStartInfo(exe)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // Arguments are passed one by one, never through a shell, so a file name can't inject anything.
        foreach (var arg in new[] { "-nostdin", "-y", "-i", step.InputPath, Audio.Contains(step.To) ? "-vn" : "-sn", step.OutputPath })
            info.ArgumentList.Add(arg);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg didn't start.");
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        _ = process.StandardOutput.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }

        if (process.ExitCode != 0)
        {
            var text = await errors;
            throw new InvalidDataException("FFmpeg couldn't convert this file." + (text.Length > 0 ? " " + text.Split('\n').LastOrDefault(l => l.Trim().Length > 0)?.Trim() : ""));
        }
        return [step.OutputPath];
    }
}
