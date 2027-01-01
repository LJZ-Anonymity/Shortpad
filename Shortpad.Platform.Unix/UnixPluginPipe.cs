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

        int pid;
        uint uid;
        if (OperatingSystem.IsLinux())
        {
            uint size = (uint)Marshal.SizeOf<LinuxCredentials>();
            if (GetLinuxCredentials(client.SafePipeHandle, 1, 17, out var credentials, ref size) != 0 ||
                size != Marshal.SizeOf<LinuxCredentials>())
                throw new IOException("无法读取插件管道对端身份。");
            pid = credentials.Pid;
            uid = credentials.Uid;
        }
        else if (OperatingSystem.IsMacOS())
        {
            uint size = sizeof(int);
            if (GetMacPeerPid(client.SafePipeHandle, 0, 2, out pid, ref size) != 0 || size != sizeof(int) ||
                GetMacPeerUser(client.SafePipeHandle, out uid, out _) != 0)
                throw new IOException("无法读取插件管道对端身份。");
        }
        else throw new PlatformNotSupportedException();

        if (pid != expectedProcessId || uid != GetEffectiveUserId())
            throw new IOException("插件管道对端进程或用户不匹配。");
    }
}
