namespace Tools.Core.Conversion;

/// <summary>
/// How far the work on this call chain has come. An engine that can tell reports from 0 to 1; the rest stay silent.
/// Set <see cref="Current"/> before starting the work and it follows every await below it.
/// </summary>
public static class WorkProgress
{
    private static readonly AsyncLocal<Action<double>?> Slot = new();

    public static Action<double>? Current
    {
        get => Slot.Value;
        set => Slot.Value = value;
    }
}
