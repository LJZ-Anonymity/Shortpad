using System.Runtime.InteropServices;
using Shortpad.Input;
using Shortpad.Helpers.Platform;

namespace Shortpad.Services.Radial;

internal static class RadialDesktop
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);

    internal static bool TryCursor(out RadialPoint point)
    {
        bool ok = GetPhysicalCursorPos(out var p);
        point = new(p.X, p.Y);
        return ok;
    }

    internal static bool IsDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    internal static bool TryFrame(RadialPoint origin, long revision, out RadialCoordinateFrame frame)
    {
        frame = default;
        try
        {
            var monitor = MonitorFromPoint(new Point { X = checked((int)origin.X), Y = checked((int)origin.Y) }, 0);
            if (monitor == 0 || GetDpiForMonitor(monitor, 0, out uint x, out uint y) != 0 || x == 0 || y == 0)
                return false;
            frame = new(origin, x, y, revision);
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or OverflowException)
        {
            return false;
        }
    }

    internal static long ForegroundIdentity() => WindowIdentity(WindowHelper.GetCurrentForegroundWindow());

    internal static long WindowIdentity(nint hwnd)
    {
        if (hwnd == 0) return 0;
        uint pid = WindowHelper.GetWindowProcessId(hwnd);
        return pid == 0 ? 0 : unchecked((long)(((ulong)pid << 32) | (uint)(nuint)hwnd));
    }
}
