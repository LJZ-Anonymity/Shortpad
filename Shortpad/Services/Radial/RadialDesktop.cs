using System.Runtime.InteropServices;
using Shortpad.Helpers.Platform;
using Shortpad.Input;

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

    [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW")] private static extern int SetWindowLong(nint hwnd, int index, int value);
    internal static void MakeNonActivating(nint hwnd)
    {
        const int exStyle = -20, flags = 0x08000000 | 0x20; // WS_EX_NOACTIVATE | WS_EX_TRANSPARENT
        if (IntPtr.Size == 8) SetWindowLongPtr(hwnd, exStyle, GetWindowLongPtr(hwnd, exStyle) | (nint)flags);
        else SetWindowLong(hwnd, exStyle, GetWindowLong(hwnd, exStyle) | flags);
    }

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