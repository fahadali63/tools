using Tools.Core.Conversion;
using Tools.Core.Formats;

namespace Tools.Core.Presets;

public readonly record struct Availability(bool CanRun, string? Reason = null);

/// <summary>Tells the UI which presets can run for the files at hand, and why not, so slices can be greyed out.</summary>
public static class PresetAvailability
{
    public static Availability Check(RoutePlanner planner, Preset preset, IEnumerable<string> files)
    {
        var target = FormatRegistry.FindById(preset.TargetFormat);
        if (target is null || !target.Writable)
            return new(false, $"Can't write {preset.TargetFormat}.");

        foreach (var file in files)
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
