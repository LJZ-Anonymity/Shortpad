using Shortpad.Models.Settings;
using SharpHook.Data;

namespace Shortpad.Services.Radial;

internal static class RadialTriggers
{
    internal const int Middle = -1, Right = -2, X1 = -3, X2 = -4;

    internal static bool IsMouse(int value) => value is >= X2 and <= Middle;
    internal static bool IsFunction(int value) => value is >= 0x7C and <= 0x87;
    internal static bool IsSupported(int value) => IsMouse(value) || IsFunction(value);
    internal static int VirtualKey(int value) => value switch
    {
        Middle => 0x04, Right => 0x02, X1 => 0x05, X2 => 0x06, _ => value
    };
    internal static int FromMouse(MouseButton button) => button switch
    {
        MouseButton.Button3 => Middle, MouseButton.Button2 => Right,
        MouseButton.Button4 => X1, MouseButton.Button5 => X2, _ => 0
    };

    // Clicks and Ctrl+clicks can coexist with a radial drag. Long presses and
    // right-button movement can activate before the radial gesture completes.
    internal static bool Conflicts(int value, OpenMainWindow? panel) => panel != null && value switch
    {
        Middle => panel.OpenMainWindowByMiddleMouseClickLonger,
        Right => panel.OpenMainWindowByRightMouseClickLonger || panel.OpenMainWindowByRightMouseClick_Move,
        _ => false
    };
}
