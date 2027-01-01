using System.Runtime.InteropServices;
using Shortpad.Platform.Input;

namespace Shortpad.Platform.Windows;

public static class WindowsDesktop
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        public uint Type;
        public NativeMouseInput Mouse;
    }

    public static bool TryReplayClick(InputMouseButton button)
    {
        var (down, up, data) = button switch
        {
            InputMouseButton.Right => (0x0008u, 0x0010u, 0u),
            InputMouseButton.X1 => (0x0080u, 0x0100u, 1u),
            InputMouseButton.X2 => (0x0080u, 0x0100u, 2u),
            _ => (0u, 0u, 0u)
        };
        if (down == 0) return false;
        NativeInput[] inputs = [
            new() { Mouse = new() { Flags = down, Data = data } },
            new() { Mouse = new() { Flags = up, Data = data } }
        ];
        return SendInput(2, inputs, Marshal.SizeOf<NativeInput>()) == 2;
    }

    public static bool TryGetPhysicalCursor(out int x, out int y)
    {
        bool result = GetPhysicalCursorPos(out var point);
        x = point.X;
        y = point.Y;
        return result;
    }

    public static bool IsKeyDown(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    public static bool TryGetMonitorDpi(int x, int y, out uint dpiX, out uint dpiY)
    {
        dpiX = dpiY = 0;
        var monitor = MonitorFromPoint(new Point { X = x, Y = y }, 0);
        return monitor != 0 && GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0 && dpiX != 0 && dpiY != 0;
    }

    public static nint GetForegroundWindowHandle() => GetForegroundWindow();

    public static uint GetWindowProcessId(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    public static bool SetWindowPosition(nint hwnd, nint after, int x, int y, int width, int height, uint flags) =>
        SetWindowPos(hwnd, after, x, y, width, height, flags);

    public static void MakeNonActivating(nint hwnd)
    {
        const int exStyle = -20, flags = 0x08000000 | 0x20;
        if (IntPtr.Size == 8) SetWindowLongPtr(hwnd, exStyle, GetWindowLongPtr(hwnd, exStyle) | (nint)flags);
        else SetWindowLong(hwnd, exStyle, GetWindowLong(hwnd, exStyle) | flags);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, NativeInput[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out Point point);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint hwnd, int index, int value);
}
