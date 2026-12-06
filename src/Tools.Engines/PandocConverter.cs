using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Engines.Infrastructure;

namespace Tools.Engines;

/// <summary>Document markup with Pandoc, an optional engine: Markdown, HTML, DOCX, ODT and EPUB into each other.</summary>
public sealed class PandocConverter(EngineStore? store) : IConverter
{
    public const string EngineId = "pandoc";

    private static readonly Dictionary<string, string> Names = new()
    {
        ["md"] = "markdown", ["html"] = "html", ["docx"] = "docx", ["odt"] = "odt", ["epub"] = "epub", ["rtf"] = "rtf",
    };

    public string Id => EngineId;
    public string DisplayName => "Pandoc";

    public IReadOnlyList<ConversionEdge> Edges { get; } =
    [
        new("md", "docx", 15), new("md", "odt", 15), new("md", "epub", 15),
        new("html", "md", 15), new("html", "epub", 15),
        new("docx", "md", 15), new("docx", "html", 15), new("docx", "epub", 15),
        new("odt", "md", 15), new("odt", "html", 15),
        new("epub", "md", 15), new("epub", "html", 15),
    ];

    public EngineStatus GetStatus() =>
        store?.IsInstalled(EngineId) == true ? EngineStatus.Ready : new(false, "Pandoc isn't installed. Add it in Settings.");

    public async Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken)
    {
        var exe = store?.ExecutablePath(EngineId) ?? throw new InvalidOperationException("Pandoc isn't installed.");
        var result = await ProcessRunner.RunAsync(exe,
            ["--sandbox", "-f", Names[step.From], "-t", Names[step.To], "-o", step.OutputPath, step.InputPath],
            Path.GetDirectoryName(step.OutputPath), TimeSpan.FromMinutes(5), cancellationToken);
        if (result.ExitCode != 0 || !File.Exists(step.OutputPath))
            throw new InvalidDataException($"Pandoc couldn't convert this file. {result.LastErrorLine}".Trim());
        return [step.OutputPath];
    }
}
