using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Engines.Infrastructure;

namespace Tools.Engines;

/// <summary>
/// Word, Excel and PowerPoint files (and their OpenDocument and older cousins) with LibreOffice in headless mode, an
/// optional engine. It runs with a private profile of its own, so it never touches a LibreOffice the user has.
/// </summary>
public sealed class LibreOfficeConverter(EngineStore? store) : IConverter
{
    public const string EngineId = "libreoffice";

    private static readonly string[] Text = ["doc", "docx", "odt", "rtf"];
    private static readonly string[] Sheets = ["xls", "xlsx", "ods"];
    private static readonly string[] Slides = ["ppt", "pptx", "odp"];

    // Old binary formats are read, never written.
    private static readonly string[] TextOut = ["docx", "odt", "rtf"];
    private static readonly string[] SheetsOut = ["xlsx", "ods"];
    private static readonly string[] SlidesOut = ["pptx", "odp"];

    public string Id => EngineId;
    public string DisplayName => "LibreOffice";

    public IReadOnlyList<ConversionEdge> Edges { get; } =
    [
        .. Text.Concat(Sheets).Concat(Slides).Select(f => new ConversionEdge(f, "pdf", 20)),
        .. Within(Text, TextOut), .. Within(Sheets, SheetsOut), .. Within(Slides, SlidesOut),
        new("csv", "xlsx", 30), new("csv", "ods", 30),
        new("html", "docx", 30), new("html", "odt", 30),
    ];

    private static IEnumerable<ConversionEdge> Within(string[] from, string[] to) =>
        from.SelectMany(a => to.Where(b => b != a).Select(b => new ConversionEdge(a, b, 20)));

    public EngineStatus GetStatus() =>
        store?.IsInstalled(EngineId) == true ? EngineStatus.Ready : new(false, "LibreOffice isn't installed. Add it in Settings.");

    public async Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken)
    {
        var exe = store?.ExecutablePath(EngineId) ?? throw new InvalidOperationException("LibreOffice isn't installed.");
        var work = Path.Combine(Path.GetDirectoryName(step.OutputPath)!, "lo-" + Guid.NewGuid().ToString("N"));
        var profile = Path.Combine(work, "profile");
        var outDir = Path.Combine(work, "out");
        Directory.CreateDirectory(outDir);
        try
        {
            // A plain copy name keeps odd characters in the user's file name away from LibreOffice's command line.
            var input = Path.Combine(work, "input." + step.From);
            File.Copy(step.InputPath, input);

            var result = await ProcessRunner.RunAsync(exe,
            [
                "--headless", "--norestore", "--nolockcheck", "--nodefault", "--nofirststartwizard",
                "-env:UserInstallation=" + new Uri(profile).AbsoluteUri,
                "--convert-to", step.To, "--outdir", outDir, input,
            ], work, TimeSpan.FromMinutes(5), cancellationToken);

            var produced = Path.Combine(outDir, "input." + step.To);
            if (!File.Exists(produced))
                throw new InvalidDataException($"LibreOffice couldn't convert this file. {result.LastErrorLine}".Trim());
            File.Move(produced, step.OutputPath, overwrite: true);
            return [step.OutputPath];
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
