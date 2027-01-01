using Shortpad.Models.Settings;
using MouseButton = Shortpad.Platform.Input.InputMouseButton;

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
        MouseButton.Middle => Middle, MouseButton.Right => Right,
        MouseButton.X1 => X1, MouseButton.X2 => X2, _ => 0
    };

    // 单击与 Ctrl+单击可以与轮盘拖动共存。长按与
    // 右键移动可能在轮盘手势完成前触发。
    internal static bool Conflicts(int value, OpenMainWindow? panel) => panel != null && value switch
    {
        Middle => panel.OpenMainWindowByMiddleMouseClickLonger,
        Right => panel.OpenMainWindowByRightMouseClickLonger || panel.OpenMainWindowByRightMouseClick_Move,
        _ => false
    };
}
