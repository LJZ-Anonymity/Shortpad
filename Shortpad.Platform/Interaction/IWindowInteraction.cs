namespace Shortpad.Platform.Interaction;

public sealed record WindowIdentity(long Handle, int ProcessId, long ProcessStartUtcTicks);
public sealed record TextInputTarget(WindowIdentity Window, long FocusHandle);

public interface IWindowInteraction
{
    WindowIdentity? CaptureWindow();
    TextInputTarget? CaptureTextTarget();
    bool TryRestore(TextInputTarget target);
    bool IsFocused(TextInputTarget target);
    bool SupportsPaste(TextInputTarget target);
    bool TryPaste(TextInputTarget target);
}
