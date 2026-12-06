namespace Tools.Core.Conversion;

/// <summary>Work that takes several files at once (merge, pack) or makes a folder (unpack). Implemented by the engines.</summary>
public interface IJobTools
{
    /// <summary>Joins PDFs in the order given.</summary>
    void MergePdfs(IReadOnlyList<string> inputs, string output, CancellationToken cancellationToken);

    /// <summary>Packs files and folders, as they are, into one archive of <paramref name="format"/> (zip, tar or tgz).</summary>
    void Pack(IReadOnlyList<string> paths, string output, string format, CancellationToken cancellationToken);

    /// <summary>Unpacks an archive into <paramref name="folder"/>, which it creates.</summary>
    void Extract(string archive, string folder, CancellationToken cancellationToken);
}
