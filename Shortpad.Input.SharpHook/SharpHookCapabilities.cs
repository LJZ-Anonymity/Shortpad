using SharpHook.Data;
using Shortpad.Platform.Input;

namespace Shortpad.Input.SharpHook;

public static class SharpHookCapabilities
{
    public static InputCapabilities FromFeatures(UioHookFeature features) => new(
        (features & UioHookFeature.EventSuppression) != 0,
        (features & UioHookFeature.AbsoluteMouseMovement) != 0,
        (features & UioHookFeature.AbsoluteMouseButtonCoordinates) != 0);
}
