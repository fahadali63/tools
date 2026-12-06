using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Engines.Infrastructure;

namespace Tools.Engines;

/// <summary>Reads the text in pictures and scans (OCR) with Tesseract, an optional engine. English by default.</summary>
public sealed class TesseractConverter(EngineStore? store) : IConverter
{
    public const string EngineId = "tesseract";
    private static readonly string[] Pictures = ["png", "jpg", "webp", "bmp"];

    public string Id => EngineId;
    public string DisplayName => "Tesseract OCR";
    public IReadOnlyList<ConversionEdge> Edges { get; } = Pictures.Select(p => new ConversionEdge(p, "txt", 30)).ToList();

    public EngineStatus GetStatus() =>
        store?.IsInstalled(EngineId) == true ? EngineStatus.Ready : new(false, "Text recognition isn't installed. Add it in Settings.");

    public async Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken)
    {
        var exe = store?.ExecutablePath(EngineId) ?? throw new InvalidOperationException("Tesseract isn't installed.");
        // Tesseract adds ".txt" to the name it is given.
        var outputBase = Path.Combine(Path.GetDirectoryName(step.OutputPath)!, Path.GetFileNameWithoutExtension(step.OutputPath));
        var tessdata = Path.Combine(Path.GetDirectoryName(exe)!, "tessdata");
        var result = await ProcessRunner.RunAsync(exe,
            [step.InputPath, outputBase, "--tessdata-dir", tessdata, "-l", "eng"],
            Path.GetDirectoryName(step.OutputPath), TimeSpan.FromMinutes(5), cancellationToken);
        var produced = outputBase + ".txt";
        if (result.ExitCode != 0 || !File.Exists(produced))
            throw new InvalidDataException($"Text recognition failed. {result.LastErrorLine}".Trim());
        if (produced != step.OutputPath) File.Move(produced, step.OutputPath, overwrite: true);
        return [step.OutputPath];
    }
}
