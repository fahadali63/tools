using Tools.Core.Conversion;
using Tools.Core.Formats;

namespace Tools.Core.Presets;

public readonly record struct Availability(bool CanRun, string? Reason = null);

/// <summary>Tells the UI which presets can run for the files at hand, and why not, so slices can be greyed out.</summary>
public static class PresetAvailability
{
    public static Availability Check(RoutePlanner planner, Preset preset, IEnumerable<string> files)
    {
        var list = files.ToList();
        if (list.Count == 0)
            return new(false, "No files.");

        if (preset.TargetFormat == FormatRegistry.Folder)
            return list.All(f => FormatRegistry.FindByPath(f)?.Category == FormatCategory.Archive)
                ? new(true) : new(false, "Only archives can be unpacked.");

        var target = FormatRegistry.FindById(preset.TargetFormat);
        if (target is null || !target.Writable)
            return new(false, $"Can't write {preset.TargetFormat}.");

        // Packing takes any files and folders as they are.
        if (preset.MergeIntoOne && target.Category == FormatCategory.Archive)
            return new(true);

        foreach (var file in list)
        {
            var from = FormatRegistry.FindByPath(file);
            if (from is null)
                return new(false, $"Unknown format: {Path.GetExtension(file)}");
            if (from.Id != target.Id && planner.Plan(from.Id, target.Id) is null)
                return new(false, $"No route from {from.Name} to {target.Name}.");
        }
        return new(true);
    }
}
