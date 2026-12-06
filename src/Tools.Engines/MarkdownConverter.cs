using System.Text;
using Markdig;
using Tools.Core.Conversion;

namespace Tools.Engines;

/// <summary>Markdown to HTML or plain text with Markdig. Raw HTML in the source is kept as written.</summary>
public sealed class MarkdownConverter : IConverter
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UseAdvancedExtensions().Build();

    public string Id => "markdig";
    public string DisplayName => "Markdown";
    public IReadOnlyList<ConversionEdge> Edges { get; } = [new("md", "html", 10), new("md", "txt", 10)];
    public EngineStatus GetStatus() => EngineStatus.Ready;

    public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<string>>(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var markdown = File.ReadAllText(step.InputPath);
        var result = step.To == "html"
            ? "<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"></head><body>\n" + Markdown.ToHtml(markdown, Pipeline) + "</body></html>\n"
            : Markdown.ToPlainText(markdown, Pipeline);
        File.WriteAllText(step.OutputPath, result, new UTF8Encoding(false));
        return [step.OutputPath];
    }, cancellationToken);
}
