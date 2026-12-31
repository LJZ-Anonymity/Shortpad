using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Shortpad.Platform.Windows;

namespace Shortpad.Platform.Text;

public sealed record TextPasteTarget(ForegroundWindowIdentity Window, long FocusHandle);

/// <summary>仅向已确认的原窗口焦点控件发送标准粘贴消息。</summary>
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
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int capacity);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SendMessageTimeout(
        nint window, uint message, nuint wParam, nint lParam, uint flags, uint timeout, out nuint result);

    public static TextPasteTarget? Capture()
    {
        if (!OperatingSystem.IsWindows() || ForegroundWindow.Capture() is not { } window) return null;
        nint foreground = GetForegroundWindow();
        if (foreground.ToInt64() != window.Handle) return null;
        uint thread = GetWindowThreadProcessId(foreground, out uint process);
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        if (thread == 0 || !GetGUIThreadInfo(thread, ref info) || info.Focus == 0) return null;
        GetWindowThreadProcessId(info.Focus, out uint focusProcess);
        return focusProcess == process ? new(window, info.Focus.ToInt64()) : null;
    }

    private static bool IsValid(TextPasteTarget target)
    {
        nint hwnd = new(target.Window.Handle);
        if (!IsWindow(hwnd) || !IsWindow(new nint(target.FocusHandle))) return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        if (pid != target.Window.ProcessId) return false;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.StartTime.ToUniversalTime().Ticks == target.Window.ProcessStartUtcTicks;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return false; }
    }

    public static bool TryRestore(TextPasteTarget target)
    {
        if (!OperatingSystem.IsWindows() || !IsValid(target)) return false;
        nint current = GetForegroundWindow();
        if (current.ToInt64() == target.Window.Handle) return true;
        GetWindowThreadProcessId(current, out uint pid);
        // 用户已经切到其他程序时，不抢回旧窗口。
        return pid == Environment.ProcessId && SetForegroundWindow(new nint(target.Window.Handle));
    }

    public static bool IsFocused(TextPasteTarget target) =>
        IsValid(target) && Capture() == target;

    public static bool SupportsPaste(TextPasteTarget target)
    {
        if (!OperatingSystem.IsWindows() || !IsValid(target)) return false;
        var name = new StringBuilder(128);
        if (GetClassName(new nint(target.FocusHandle), name, name.Capacity) == 0) return false;
        string value = name.ToString();
        return value.Equals("Edit", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryPaste(TextPasteTarget target)
    {
        if (!SupportsPaste(target) || !IsFocused(target)) return false;
        return SendMessageTimeout(new nint(target.FocusHandle), 0x0302, 0, 0, 0x0002, 500, out _) != 0;
    }
}
