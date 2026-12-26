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

    // Reserve a physical button used by the panel, including long-press and chord variants.
    internal static bool Conflicts(int value, OpenMainWindow? panel) => panel != null && value switch
    {
        Middle => panel.OpenMainWindowByMiddleMouseClick || panel.OpenMainWindowByMiddleMouseClickLonger ||
                  panel.OpenMainWindowByCtrl_MiddleMouseClick,
        Right => panel.OpenMainWindowByRightMouseClickLonger || panel.OpenMainWindowByRightMouseClick_Move ||
                 panel.OpenMainWindowByCtrl_RightMouseClick,
        X1 => panel.OpenMainWindowByX1MouseClick,
        X2 => panel.OpenMainWindowByX2MouseClick,
        _ => false
    };
}