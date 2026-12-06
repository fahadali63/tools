using Tools.Core.Conversion;

namespace Tools.Engines;

/// <summary>Repacks archives: ZIP, TAR and TAR.GZ into each other, through a private folder.</summary>
public sealed class ArchiveConverter : IConverter
{
    private static readonly string[] Kinds = ["zip", "tar", "tgz"];

    public string Id => "archives";
    public string DisplayName => "Archives";
    public IReadOnlyList<ConversionEdge> Edges { get; } =
        Kinds.SelectMany(a => Kinds.Where(b => b != a).Select(b => new ConversionEdge(a, b))).ToList();
    public EngineStatus GetStatus() => EngineStatus.Ready;

    public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken) => Task.Run<IReadOnlyList<string>>(() =>
    {
        var temp = Path.Combine(Path.GetDirectoryName(step.OutputPath)!, "unpacked-" + Guid.NewGuid().ToString("N"));
        try
        {
            ArchiveTools.Extract(step.InputPath, temp, cancellationToken);
            var top = Directory.EnumerateFileSystemEntries(temp).Order(StringComparer.Ordinal).ToList();
            ArchiveTools.Pack(top, step.OutputPath, step.To, cancellationToken);
            return [step.OutputPath];
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }, cancellationToken);
}
