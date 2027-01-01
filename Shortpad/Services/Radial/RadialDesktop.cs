using Shortpad.Platform.Windows;
using Shortpad.Input;
using MouseButton = Shortpad.Platform.Input.InputMouseButton;

namespace Shortpad.Services.Radial;

internal static class RadialDesktop
{
    internal static void ReplayClick(MouseButton button)
    {
        if (button is not (MouseButton.Right or MouseButton.X1 or MouseButton.X2)) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            if (!WindowsDesktop.TryReplayClick(button))
                Shortpad.Helpers.Common.AppLog.Warn("无法恢复鼠标单击，目标程序可能具有更高权限。");
        });
    }

    internal static void MakeNonActivating(nint hwnd) => WindowsDesktop.MakeNonActivating(hwnd);

    internal static bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags) =>
        WindowsDesktop.SetWindowPosition(hwnd, after, x, y, width, height, flags);

    internal static bool TryCursor(out RadialPoint point)
    {
        bool ok = WindowsDesktop.TryGetPhysicalCursor(out int x, out int y);
        point = new(x, y);
        return ok;
    }

    internal static bool IsDown(int key) => WindowsDesktop.IsKeyDown(key);

    internal static bool TryFrame(RadialPoint origin, long revision, out RadialCoordinateFrame frame)
    {
        frame = default;
        try
        {
            if (!WindowsDesktop.TryGetMonitorDpi(checked((int)origin.X), checked((int)origin.Y), out uint x, out uint y))
                return false;
            frame = new(origin, x, y, revision);
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or OverflowException)
        {
            return false;
        }
    }

    internal static long ForegroundIdentity() => WindowIdentity(WindowsDesktop.GetForegroundWindowHandle());

    internal static long WindowIdentity(nint hwnd)
    {
        if (hwnd == 0) return 0;
        uint pid = WindowsDesktop.GetWindowProcessId(hwnd);
        return pid == 0 ? 0 : unchecked((long)(((ulong)pid << 32) | (uint)(nuint)hwnd));
    }
}
