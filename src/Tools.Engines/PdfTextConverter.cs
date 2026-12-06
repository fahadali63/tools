using System.Text;
using Tools.Core.Conversion;
using UglyToad.PdfPig;

namespace Tools.Engines;

/// <summary>PDF to plain text with PdfPig, one blank line between pages. No OCR: scans give no text.</summary>
public sealed class PdfTextConverter : IConverter
{
    public string Id => "pdfpig";
    public string DisplayName => "PDF text";
    public IReadOnlyList<ConversionEdge> Edges { get; } = [new("pdf", "txt", 10)];
    public EngineStatus GetStatus() => EngineStatus.Ready;

    public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<string>>(() =>
    {
        using var document = PdfDocument.Open(step.InputPath);
        var text = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (text.Length > 0) text.Append("\n\n");
            text.Append(page.Text);
        }
        if (string.IsNullOrWhiteSpace(text.ToString()))
            throw new InvalidOperationException("This PDF has no text layer, it may be a scan or a picture. Install the OCR engine to read it.");
        File.WriteAllText(step.OutputPath, text.ToString(), new UTF8Encoding(false));
        return [step.OutputPath];
    }, cancellationToken);
}
