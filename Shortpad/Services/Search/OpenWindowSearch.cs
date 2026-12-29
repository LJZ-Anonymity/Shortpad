using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Text;

namespace Shortpad.Services.Search;

internal sealed record OpenWindowTarget(nint Handle, uint ProcessId, string Title, string ProcessName);

/// <summary>枚举可切换的顶层可见窗口，并在激活前重新核对句柄、进程和标题。</summary>
internal static class OpenWindowSearch
{
    private delegate bool EnumWindowProc(nint handle, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowProc callback, nint parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint handle);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint handle, StringBuilder text, int length);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint handle, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint handle);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(nint handle, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint handle);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint handle, int attribute, out int value, int size);

    private static string Title(nint handle)
    {
        var text = new StringBuilder(1024);
        GetWindowText(handle, text, text.Capacity);
        return text.ToString();
    }

    internal static OpenWindowTarget? Read(nint handle)
    {
        if (handle == 0 || !IsWindow(handle) || !IsWindowVisible(handle)) return null;
        // 14 为 DWMWA_CLOAKED，排除实际不可见的窗口。
        if (DwmGetWindowAttribute(handle, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return null;
        string title = Title(handle);
        if (string.IsNullOrWhiteSpace(title)) return null;
        GetWindowThreadProcessId(handle, out uint pid);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        string name = "";
        try { using var process = Process.GetProcessById((int)pid); name = process.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return new(handle, pid, title, name);
    }

    internal static IReadOnlyList<OpenWindowTarget> Snapshot(CancellationToken token)
    {
        var windows = new List<OpenWindowTarget>();
        EnumWindows((handle, _) =>
        {
            if (token.IsCancellationRequested) return false;
            if (Read(handle) is { } window) windows.Add(window);
            return true;
        }, 0);
        return token.IsCancellationRequested ? [] : windows;
    }

    internal static bool Activate(OpenWindowTarget target)
    {
        // 句柄可能已被系统复用，激活前必须确认 PID 和标题仍与快照一致。
        if (!IsWindow(target.Handle) || !IsWindowVisible(target.Handle)) return false;
        GetWindowThreadProcessId(target.Handle, out uint pid);
        if (pid != target.ProcessId || !string.Equals(Title(target.Handle), target.Title, StringComparison.Ordinal)) return false;
        if (IsIconic(target.Handle)) ShowWindowAsync(target.Handle, 9);
        return SetForegroundWindow(target.Handle);
    }
}
