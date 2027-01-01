namespace Shortpad.Platform.Input;

public readonly record struct InputCapabilities(
    bool CanSuppressEvents,
    bool HasAbsoluteMouseMovement,
    bool HasAbsoluteMouseButtons);
