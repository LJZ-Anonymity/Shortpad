using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Shortpad.Platform.Unix;

public static class UnixPluginPipe
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LinuxCredentials
    {
        public int Pid;
        public uint Uid;
        public uint Gid;
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    [DllImport("libc", EntryPoint = "getsockopt", SetLastError = true)]
    private static extern int GetLinuxCredentials(SafePipeHandle socket, int level, int option,
        out LinuxCredentials credentials, ref uint length);

    [DllImport("libc", EntryPoint = "getsockopt", SetLastError = true)]
    private static extern int GetMacPeerPid(SafePipeHandle socket, int level, int option,
        out int pid, ref uint length);

    [DllImport("libc", EntryPoint = "getpeereid", SetLastError = true)]
    private static extern int GetMacPeerUser(SafePipeHandle socket, out uint uid, out uint gid);

    public static void VerifyServerProcess(NamedPipeClientStream client, int expectedProcessId)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (expectedProcessId <= 0 || !client.IsConnected) throw new IOException("插件管道或进程无效。");
        if (VerifyCurrentUser(client) != expectedProcessId)
            throw new IOException("插件管道对端进程或用户不匹配。");
    }

    internal static uint CurrentUserId()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        return GetEffectiveUserId();
    }

    internal static int VerifyCurrentUser(PipeStream pipe)
    {
        if (!pipe.IsConnected) throw new IOException("管道未连接。");

        int pid;
        uint uid;
        if (OperatingSystem.IsLinux())
        {
            uint size = (uint)Marshal.SizeOf<LinuxCredentials>();
            if (GetLinuxCredentials(pipe.SafePipeHandle, 1, 17, out var credentials, ref size) != 0 ||
                size != Marshal.SizeOf<LinuxCredentials>())
                throw new IOException("无法读取插件管道对端身份。");
            pid = credentials.Pid;
            uid = credentials.Uid;
        }
        else if (OperatingSystem.IsMacOS())
        {
            uint size = sizeof(int);
            if (GetMacPeerPid(pipe.SafePipeHandle, 0, 2, out pid, ref size) != 0 || size != sizeof(int) ||
                GetMacPeerUser(pipe.SafePipeHandle, out uid, out _) != 0)
                throw new IOException("无法读取插件管道对端身份。");
        }
        else throw new PlatformNotSupportedException();

        if (pid <= 0 || uid != GetEffectiveUserId())
            throw new IOException("管道对端进程或用户不匹配。");
        return pid;
    }
}
