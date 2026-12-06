using Tools.Core.Conversion;

namespace Tools.Engines;

/// <summary>The engines' implementation of the many-files and folder jobs.</summary>
public sealed class JobTools : IJobTools
{
    public void MergePdfs(IReadOnlyList<string> inputs, string output, CancellationToken cancellationToken) =>
        PdfTools.Merge(inputs, output, cancellationToken);

    public void Pack(IReadOnlyList<string> paths, string output, string format, CancellationToken cancellationToken) =>
        ArchiveTools.Pack(paths, output, format, cancellationToken);

    public void Extract(string archive, string folder, CancellationToken cancellationToken) =>
        ArchiveTools.Extract(archive, folder, cancellationToken);
}
