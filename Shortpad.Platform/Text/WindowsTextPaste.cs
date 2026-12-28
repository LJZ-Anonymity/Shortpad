using System.Runtime.InteropServices;
using Shortpad.Platform.Windows;

namespace Shortpad.Platform.Text;

// Narrow paste support for controls that implement WM_PASTE. No arbitrary key injection.
public static class WindowsTextPaste
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Rect CaretRect;
    }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint threadId, ref GuiInfo info);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SendMessageTimeout(
        nint window, uint message, nuint wParam, nint lParam, uint flags, uint timeout, out nuint result);

    public static nint CaptureTarget(ForegroundWindowIdentity? expected = null)
    {
        if (!OperatingSystem.IsWindows()) return 0;
        nint foreground = GetForegroundWindow();
        if (expected is not null && (foreground.ToInt64() != expected.Handle || ForegroundWindow.Capture() != expected)) return 0;
        uint thread = GetWindowThreadProcessId(foreground, out uint process);
        if (thread == 0 || process == Environment.ProcessId) return 0;
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (!GetGUIThreadInfo(thread, ref info) || info.Focus == 0) return 0;
        GetWindowThreadProcessId(info.Focus, out uint focusProcess);
        return focusProcess == process ? info.Focus : 0;
    }

    public static bool TryPaste(nint target, ForegroundWindowIdentity? expected = null)
    {
        if (target == 0 || CaptureTarget(expected) != target) return false;
        return SendMessageTimeout(target, 0x0302, 0, 0, 0x0002, 500, out _) != 0;
    }
}
