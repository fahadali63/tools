using System.Globalization;

namespace Tools.Core.Toolkit;

/// <summary>What a tool takes in. The UI builds its input panel from this.</summary>
public enum ToolInput
{
    /// <summary>Nothing: generators and calculators work from parameters alone.</summary>
    None,
    /// <summary>A block of text.</summary>
    Text,
    /// <summary>One file.</summary>
    File,
    /// <summary>One or more files, handled together (merge, stitch, join).</summary>
    Files,
    /// <summary>Files and folders; folders are read with everything inside them.</summary>
    Folder,
}

public enum ParamType { Text, Number, Bool, Choice }

/// <summary>One option on a tool's panel.</summary>
public sealed record ToolParam(
    string Name,
    string Label,
    ParamType Type = ParamType.Text,
    string? Default = null,
    IReadOnlyList<string>? Choices = null,
    double? Min = null,
    double? Max = null);

/// <summary>A tool run: the input plus the values the user set. Missing values fall back to the param defaults.</summary>
public sealed record ToolRequest(
    string? Text = null,
    IReadOnlyList<string>? Files = null,
    IReadOnlyDictionary<string, string>? Values = null,
    string? OutputFolder = null)
{
    public IReadOnlyList<string> InputFiles => Files ?? [];
}

/// <summary>What came out: text to show or copy, files written, or both.</summary>
public sealed record ToolResult(string? Text, IReadOnlyList<string> Files)
{
    public static ToolResult OfText(string text) => new(text, []);
    public static ToolResult OfFiles(params string[] files) => new(null, files);
}

/// <summary>A user mistake the UI should show as is (bad page list, wrong password, invalid JSON...).</summary>
public sealed class ToolException(string message) : Exception(message);

/// <summary>
/// One JellyKit-style tool. Unlike converters, tools are picked by name from a list, and they
/// often take text instead of files. Everything runs on the device.
/// </summary>
public interface ITool
{
    /// <summary>Stable id, e.g. "camel-case". Matches the JellyKit slug where there is one.</summary>
    string Id { get; }
    string Name { get; }
    string Category { get; }
    ToolInput Input { get; }
    IReadOnlyList<ToolParam> Params { get; }
    Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Reads the values of one run, checked against the tool's params.</summary>
public sealed class ToolArgs(IReadOnlyList<ToolParam> parameters, IReadOnlyDictionary<string, string>? values)
{
    private string? Raw(string name)
    {
        if (values != null && values.TryGetValue(name, out var v)) return v;
        return parameters.FirstOrDefault(p => p.Name == name)?.Default;
    }

    public string Text(string name, string fallback = "") => Raw(name) ?? fallback;

    public bool Bool(string name, bool fallback = false)
    {
        var raw = Raw(name);
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        return raw.Trim().ToLowerInvariant() is "true" or "1" or "yes" or "on";
    }

    public double Number(string name, double fallback = 0)
    {
        var raw = Raw(name);
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value))
            throw new ToolException($"\"{raw}\" is not a number.");
        var p = parameters.FirstOrDefault(x => x.Name == name);
        if (p?.Min is { } min && value < min) throw new ToolException($"{p.Label} must be at least {min.ToString(CultureInfo.InvariantCulture)}.");
        if (p?.Max is { } max && value > max) throw new ToolException($"{p.Label} must be at most {max.ToString(CultureInfo.InvariantCulture)}.");
        return value;
    }

    public int Int(string name, int fallback = 0) => (int)Math.Round(Number(name, fallback));

    public string Choice(string name)
    {
        var p = parameters.First(x => x.Name == name);
        var raw = Raw(name) ?? p.Choices![0];
        var match = p.Choices!.FirstOrDefault(c => string.Equals(c, raw, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ToolException($"{p.Label} must be one of: {string.Join(", ", p.Choices!)}.");
    }
}

/// <summary>Shorthand for the many tools that are one function from text (and options) to text.</summary>
public sealed class TextTool(
    string id, string name, string category,
    Func<string, ToolArgs, string> run,
    params ToolParam[] parameters) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => category;
    public ToolInput Input => ToolInput.Text;
    public IReadOnlyList<ToolParam> Params => parameters;

    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(ToolResult.OfText(run(request.Text ?? "", new ToolArgs(parameters, request.Values))));
}

/// <summary>A tool that makes text from options alone (UUIDs, passwords, lorem ipsum, calculators).</summary>
public sealed class GeneratorTool(
    string id, string name, string category,
    Func<ToolArgs, string> run,
    params ToolParam[] parameters) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => category;
    public ToolInput Input => ToolInput.None;
    public IReadOnlyList<ToolParam> Params => parameters;

    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(ToolResult.OfText(run(new ToolArgs(parameters, request.Values))));
}

/// <summary>A tool that works on files on disk. Outputs go next to the input or into the request's folder.</summary>
public sealed class FileTool(
    string id, string name, string category, ToolInput input,
    Func<ToolRequest, ToolArgs, CancellationToken, Task<ToolResult>> run,
    params ToolParam[] parameters) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => category;
    public ToolInput Input => input;
    public IReadOnlyList<ToolParam> Params => parameters;

    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default)
    {
        if (request.InputFiles.Count == 0) throw new ToolException("Add a file first.");
        if (input == ToolInput.File && request.InputFiles.Count > 1) throw new ToolException("This tool takes one file at a time.");
        foreach (var f in request.InputFiles)
            if (!System.IO.File.Exists(f)) throw new ToolException($"File not found: {Path.GetFileName(f)}");
        return run(request, new ToolArgs(parameters, request.Values), cancellationToken);
    }
}

/// <summary>Another name for a tool, so an id people know (such as a JellyKit slug) finds it.</summary>
public sealed class AliasTool(string id, string name, ITool target) : ITool
{
    public string Id => id;
    public string Name => name;
    public string Category => target.Category;
    public ToolInput Input => target.Input;
    public IReadOnlyList<ToolParam> Params => target.Params;
    public ITool Target => target;
    public Task<ToolResult> RunAsync(ToolRequest request, CancellationToken cancellationToken = default) => target.RunAsync(request, cancellationToken);
}

/// <summary>Every tool, findable by id and grouped by category.</summary>
public sealed class ToolCatalog
{
    private readonly Dictionary<string, ITool> _byId = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<ITool> All { get; }

    public ToolCatalog(IEnumerable<ITool> tools)
    {
        var list = new List<ITool>();
        foreach (var tool in tools)
        {
            if (!_byId.TryAdd(tool.Id, tool)) throw new InvalidOperationException($"Two tools share the id \"{tool.Id}\".");
            list.Add(tool);
        }
        All = list;
    }

    public ITool? Find(string id) => _byId.GetValueOrDefault(id);

    public ITool Get(string id) => Find(id) ?? throw new ToolException($"No tool called \"{id}\".");

    public IEnumerable<IGrouping<string, ITool>> ByCategory() => All.GroupBy(t => t.Category);

    /// <summary>Search by words in the id or name, e.g. "pdf rot" finds "Rotate PDF".</summary>
    public IEnumerable<ITool> Search(string query)
    {
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return All.Where(t => words.All(w =>
            t.Id.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            t.Name.Contains(w, StringComparison.OrdinalIgnoreCase) ||
            t.Category.Contains(w, StringComparison.OrdinalIgnoreCase)));
    }
}
