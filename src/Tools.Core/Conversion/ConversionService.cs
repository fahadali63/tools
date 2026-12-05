using Tools.Core.Formats;

namespace Tools.Core.Conversion;

public sealed record ConversionResult(string Source, string? Output, string? Error)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Runs one file through a planned route. Intermediate files live in a private work folder that is always removed.
/// Everything happens on this device: nothing is uploaded.
/// </summary>
public sealed class ConversionService(RoutePlanner planner)
{
    public async Task<ConversionResult> ConvertAsync(string source, string targetFormat, string? outputFolder = null,
        ConversionOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(source))
            return new(source, null, "The file doesn't exist.");
        var from = FormatRegistry.FindByPath(source);
        if (from is null)
            return new(source, null, $"Unknown format: {Path.GetExtension(source)}");
        var to = FormatRegistry.FindById(targetFormat);
        if (to is null || !to.Writable)
            return new(source, null, $"Can't write {targetFormat}.");
        var route = planner.Plan(from.Id, to.Id);
        if (route is null)
            return new(source, null, $"No route from {from.Name} to {to.Name}.");
        if (route.Steps.Count == 0)
            return new(source, null, "The file is already in that format.");

        var workDir = Path.Combine(Path.GetTempPath(), "tools-work", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        var finalPath = OutputPathResolver.Resolve(source, to.Extensions[0], outputFolder);
        try
        {
            var current = source;
            for (var i = 0; i < route.Steps.Count; i++)
            {
                var step = route.Steps[i];
                var last = i == route.Steps.Count - 1;
                var ext = FormatRegistry.FindById(step.To)?.Extensions[0] ?? step.To;
                var outPath = last ? finalPath + ".part" : Path.Combine(workDir, $"step{i}.{ext}");
                await step.Converter.ConvertAsync(new ConversionStep(current, step.From, step.To, outPath, options), cancellationToken);
                current = outPath;
            }
            File.Move(current, finalPath);
            return new(source, finalPath, null);
        }
        catch (OperationCanceledException)
        {
            return new(source, null, "Cancelled.");
        }
        catch (Exception ex)
        {
            return new(source, null, ex.Message);
        }
        finally
        {
            TryDelete(finalPath + ".part");
            try { Directory.Delete(workDir, recursive: true); } catch (IOException) { }
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}
