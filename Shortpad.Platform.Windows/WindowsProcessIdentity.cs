using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Shortpad.Platform.Processes;

namespace Shortpad.Platform.Windows;

public static class WindowsProcessIdentity
{
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder exeName, ref uint size);

    /// <summary>
    /// 识别当前前台窗口所属的程序
    /// </summary>
    public static ProcessIdentity GetForeground()
    {
        return FromWindow(GetForegroundWindow());
    }

    /// <summary>
    /// 识别指定窗口所属的程序
    /// </summary>
    public static ProcessIdentity FromWindow(nint windowHandle)
    {
        if (windowHandle == IntPtr.Zero) return ProcessIdentity.Unknown;

        try
        {
            GetWindowThreadProcessId(windowHandle, out uint processId);
            return FromProcessId(processId);
        }
        catch
        {
            return ProcessIdentity.Unknown;
        }
    }

    /// <summary>
    /// 识别指定进程
    /// </summary>
    public static ProcessIdentity FromProcessId(uint processId)
    {
        if (processId == 0) return ProcessIdentity.Unknown;

        // 1) 优先取完整路径：同时得到进程名和路径
        string exePath = TryGetImagePath(processId);
        if (exePath.Length > 0)
        {
            string name = ProcessNameNormalizer.Normalize(exePath);
            if (name.Length > 0) return new ProcessIdentity(name, exePath);
        }

        // 2) 退回 Process.ProcessName（只有进程名，没有路径）
        try
        {
            using var process = Process.GetProcessById((int)processId);
            string name = ProcessNameNormalizer.Normalize(process.ProcessName);
            if (name.Length > 0) return new ProcessIdentity(name, string.Empty);
        }
        catch
        {
            // 进程已退出或无权限
        }

        return ProcessIdentity.Unknown;
    }

    private static string TryGetImagePath(uint processId)
    {
        nint handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (handle == IntPtr.Zero) return string.Empty;

        try
        {
            var buffer = new StringBuilder(1024);
            uint size = (uint)buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}
