using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Shortpad.Platform.Windows;

public static class WindowsPluginPipe
{
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(
        Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint serverProcessId);

    public static NamedPipeServerStream CreateServer(string pipeName)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new IOException("无法确认当前用户，拒绝创建插件管道。");
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.WriteThrough | PipeOptions.Asynchronous, 0, 0, security);
    }

    public static NamedPipeClientStream CreateClient(string pipeName) =>
        new(".", pipeName, PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize,
            PipeOptions.Asynchronous | PipeOptions.WriteThrough,
            TokenImpersonationLevel.None, HandleInheritability.None);

    public static void VerifyServerProcess(NamedPipeClientStream client, int expectedProcessId)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        if (!GetNamedPipeServerProcessId(client.SafePipeHandle, out uint actual))
            throw new IOException($"无法获取管道对端 PID（Win32 错误 {Marshal.GetLastWin32Error()}）");
        if (actual != (uint)expectedProcessId)
            throw new IOException($"管道对端 PID 不匹配：期望 {expectedProcessId}，实际 {actual}。");
    }
}
