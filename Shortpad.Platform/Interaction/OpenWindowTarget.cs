namespace Shortpad.Platform.Interaction;

public sealed record OpenWindowTarget(nint Handle, uint ProcessId, string Title, string ProcessName)
{
    public long? ProcessStartUtcTicks { get; init; }
}
