using Tools.Core.Formats;

namespace Tools.Core.Conversion;

/// <summary>What happened to one source file. <see cref="Outputs"/> may hold several files (one per PDF page).</summary>
public sealed record ConversionResult(string Source, IReadOnlyList<string> Outputs, string? Error)
{
    public bool Succeeded => Error is null;
    public string? Output => Outputs.Count > 0 ? Outputs[0] : null;
    public static ConversionResult Fail(string source, string error) => new(source, [], error);
}

/// <summary>
/// Runs one file through a planned route. Every step writes into a private work folder that is always removed; only
/// finished results are moved to their place. Everything happens on this device: nothing is uploaded.
/// </summary>
public sealed class ConversionService(RoutePlanner planner)
{
    public RoutePlanner Planner { get; } = planner;

    public async Task<ConversionResult> ConvertAsync(string source, string targetFormat, string? outputFolder = null,
        ConversionOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(source))
            return ConversionResult.Fail(source, "The file doesn't exist.");
        var from = FormatRegistry.FindByPath(source);
        if (from is null)
            return ConversionResult.Fail(source, $"Unknown format: {Path.GetExtension(source)}");
        var to = FormatRegistry.FindById(targetFormat);
        if (to is null || !to.Writable)
            return ConversionResult.Fail(source, $"Can't write {targetFormat}.");
        var route = Planner.Plan(from.Id, to.Id);
        if (route is null)
            return ConversionResult.Fail(source, $"No route from {from.Name} to {to.Name}.");
        if (route.Steps.Count == 0)
            return ConversionResult.Fail(source, "The file is already in that format.");

        var workDir = Path.Combine(Path.GetTempPath(), "tools-work", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        var placed = new List<string>();
        try
        {
            IReadOnlyList<string> current = [source];
            for (var i = 0; i < route.Steps.Count; i++)
            {
                var step = route.Steps[i];
                var ext = FormatRegistry.FindById(step.To)?.Extensions[0] ?? step.To;
                var next = new List<string>();
                for (var k = 0; k < current.Count; k++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var outPath = Path.Combine(workDir, $"s{i}_{k}.{ext}");
                    var produced = await step.Converter.ConvertAsync(
                        new ConversionStep(current[k], step.From, step.To, outPath, options), cancellationToken);
                    next.AddRange(produced);
                }
                if (next.Count == 0)
                    return ConversionResult.Fail(source, $"{step.Converter.DisplayName} wrote nothing.");
                current = next;
            }

            if (outputFolder is not null)
                Directory.CreateDirectory(outputFolder);
            var finalExt = to.Extensions[0];
            if (current.Count == 1)
            {
                var dest = OutputPathResolver.Resolve(source, finalExt, outputFolder);
                File.Move(current[0], dest);
                placed.Add(dest);
            }
            else
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(source))!;
                var name = FormatRegistry.NameWithoutExtension(source);
                for (var n = 0; n < current.Count; n++)
                {
                    var dest = OutputPathResolver.Resolve(Path.Combine(dir, $"{name}-{n + 1}.{finalExt}"), finalExt, outputFolder);
                    File.Move(current[n], dest);
                    placed.Add(dest);
                }
            }
            return new(source, placed, null);
        }
        catch (OperationCanceledException)
        {
            RemovePlaced(placed);
            return ConversionResult.Fail(source, "Cancelled.");
        }
        catch (Exception ex)
        {
            RemovePlaced(placed);
            return ConversionResult.Fail(source, ex.Message);
        }
        finally
        {
            try { Directory.Delete(workDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void RemovePlaced(List<string> placed)
    {
        foreach (var path in placed)
            try { File.Delete(path); } catch (IOException) { }
        placed.Clear();
    }
}
