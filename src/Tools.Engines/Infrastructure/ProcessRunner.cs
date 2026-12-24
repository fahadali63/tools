using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Tools.Core.Conversion;

namespace Tools.Engines.Infrastructure;

public sealed record ProcessResult(int ExitCode, string Output, string Error)
{
    /// <summary>The last non-empty line of the error output, for messages.</summary>
    public string LastErrorLine => Error.Split('\n').LastOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
}

/// <summary>
/// Runs an engine's program. Arguments are passed one by one, never through a shell, so a file name can't inject a
/// command. Cancelling or a time-out kills the program and everything it started.
/// </summary>
public static partial class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(string exe, IEnumerable<string> args, string? workingDirectory = null,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var info = new ProcessStartInfo(exe)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory ?? Path.GetTempPath(),
        };
        foreach (var arg in args)
            info.ArgumentList.Add(arg);

        using var process = Process.Start(info) ?? throw new InvalidOperationException($"{Path.GetFileName(exe)} didn't start.");
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = WorkProgress.Current is { } report ? FollowAsync(process.StandardError, report) : process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeout is { } t) limit.CancelAfter(t);
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"{Path.GetFileName(exe)} took too long and was stopped.");
        }
        return new ProcessResult(process.ExitCode, await output, await error);
    }

    // FFmpeg prints how long the source is, then the time it has reached ("time=00:01:12.40"), on lines ended by a carriage return.
    private static async Task<string> FollowAsync(StreamReader reader, Action<double> report)
    {
        var all = new StringBuilder();
        var buffer = new char[2048];
        double total = 0;
        int read;
        while ((read = await reader.ReadAsync(buffer, CancellationToken.None)) > 0)
        {
            all.Append(buffer, 0, read);
            var tail = all.ToString(Math.Max(0, all.Length - read - 200), Math.Min(all.Length, read + 200));
            foreach (Match m in Length().Matches(tail)) total = Math.Max(total, Seconds(m));
            if (total > 0 && Reached().Matches(tail).LastOrDefault() is { } at) report(Math.Clamp(Seconds(at) / total, 0, 0.99));
        }
        return all.ToString();
    }

    private static double Seconds(Match m) => int.Parse(m.Groups[1].Value) * 3600 + int.Parse(m.Groups[2].Value) * 60 + int.Parse(m.Groups[3].Value);

    [GeneratedRegex(@"Duration: (\d+):(\d\d):(\d\d)")] private static partial Regex Length();
    [GeneratedRegex(@"time=(\d+):(\d\d):(\d\d)")] private static partial Regex Reached();
}
