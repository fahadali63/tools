using System.Diagnostics;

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
public static class ProcessRunner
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
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);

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
}
