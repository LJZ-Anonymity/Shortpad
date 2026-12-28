using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Shortpad.Platform.Windows;

public sealed record ForegroundWindowIdentity(long Handle, int ProcessId, long ProcessStartUtcTicks);

// Capture identity only. Plugins own any Windows-specific operation and must revalidate it.
public static class ForegroundWindow
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);

    public static ForegroundWindowIdentity? Capture()
    {
        if (!OperatingSystem.IsWindows()) return null;
        nint hwnd = GetForegroundWindow();
        if (hwnd == 0 || GetWindowThreadProcessId(hwnd, out uint pid) == 0 ||
            pid == Environment.ProcessId || pid > int.MaxValue) return null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return new(hwnd.ToInt64(), (int)pid, process.StartTime.ToUniversalTime().Ticks);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return null; }
    }
}
