namespace Tools.Core.Conversion;

/// <summary>One direct conversion an engine can do. Cost is relative: 10 is a normal direct conversion.</summary>
public readonly record struct ConversionEdge(string From, string To, int Cost = 10);

/// <summary>Whether an engine can run right now (a bundled library always can; an optional tool may not).</summary>
public readonly record struct EngineStatus(bool Available, string? Reason = null)
{
    public static EngineStatus Ready { get; } = new(true);
}

/// <summary>Per-conversion settings that engines may read. Engines ignore what doesn't apply to them.</summary>
public sealed record ConversionOptions
{
    public static ConversionOptions Default { get; } = new();

    /// <summary>Quality for lossy image formats, 1 to 100.</summary>
    public int ImageQuality { get; init; } = 90;

    /// <summary>Pages to use from a paged source, like "1-3,5". Null or empty means every page.</summary>
    public string? Pages { get; init; }

    /// <summary>Largest width or height for pictures, in pixels; 0 keeps the size. Pictures are only ever made smaller.</summary>
    public int MaxWidth { get; init; }

    public int MaxHeight { get; init; }
}

/// <summary>One step of a route: convert <see cref="InputPath"/> from one format to another, writing into <see cref="OutputPath"/>.</summary>
public sealed record ConversionStep(string InputPath, string From, string To, string OutputPath, ConversionOptions? Options = null)
{
    public ConversionOptions Settings => Options ?? ConversionOptions.Default;
}

/// <summary>
/// The contract every engine implements. Adding an engine means one class plus one line in the engine list.
/// Implementations must be thread safe, honour cancellation and never modify the input file.
/// </summary>
public interface IConverter
{
    string Id { get; }
    string DisplayName { get; }
    IReadOnlyList<ConversionEdge> Edges { get; }
    EngineStatus GetStatus();
    /// <summary>
    /// Converts one file. Writes <see cref="ConversionStep.OutputPath"/>, or for several results (one picture per PDF
    /// page) files next to it named "stem-1.ext", "stem-2.ext" and so on. Returns every file written, in order.
    /// </summary>
    Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken cancellationToken);
}
