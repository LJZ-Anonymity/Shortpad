using System.Security.AccessControl;
using System.IO;
using System.IO.Pipes;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Shortpad.Platform.Files;

namespace Shortpad.Platform.Windows;

public sealed class FileImportPipe : IFileImportListener
{
    private static readonly UTF8Encoding Encoding = new(false, true);
    private readonly CancellationTokenSource stop = new();
    private readonly Func<string, bool> accept;
    private readonly string name;
    private readonly object lifecycle = new();
    private Task? server;
    private bool disposed;
    private readonly Action<string>? diagnostic;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint id);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint id);

    private static SecurityIdentifier CurrentUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User ?? throw new InvalidOperationException("无法识别用户。");
    }

    private static PipeSecurity UserOnlySecurity()
    {
        var user = CurrentUser();
        var security = new PipeSecurity();
        security.SetOwner(user);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        // 网络登录绝不能访问此仅限本机的端点。
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
            PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.ReadWrite | PipeAccessRights.ReadPermissions | PipeAccessRights.CreateNewInstance,
            AccessControlType.Allow));
        return security;
    }

    private static bool IsOwnedByCurrentUser(PipeStream pipe)
    {
        try
        {
            var owner = pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
            return CurrentUser().Equals(owner);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string PipeName()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        string key = identity.User?.Value ?? throw new InvalidOperationException("无法识别用户。");
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.GetBytes(key + "|" + (System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? throw new InvalidOperationException()))))[..24];
        return $"Shortpad.FileImport.{process.SessionId}.{hash}";
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);

    private static bool SameSession(SafePipeHandle pipe, bool serverSide)
    {
        bool ok = serverSide ? GetNamedPipeClientProcessId(pipe, out uint pid) : GetNamedPipeServerProcessId(pipe, out pid);
        return ok && ProcessIdToSessionId(pid, out uint peerSession) &&
            ProcessIdToSessionId((uint)Environment.ProcessId, out uint ourSession) && peerSession == ourSession;
    }

    public FileImportPipe(Func<string, bool> accept, string? testPipeName = null, Action<string>? diagnostic = null)
    {
        this.diagnostic = diagnostic;
        this.accept = accept;
        name = testPipeName ?? PipeName();
    }
    public void Start()
    {
        lock (lifecycle)
        {
            if (disposed) throw new ObjectDisposedException(nameof(FileImportPipe));
            server ??= Task.Run(ServeAsync);
        }
    }

    private async Task ServeAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous, 0, 0, UserOnlySecurity());
                diagnostic?.Invoke("listening");
                await pipe.WaitForConnectionAsync(stop.Token);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                if (!SameSession(pipe.SafePipeHandle, true)) { diagnostic?.Invoke("session-rejected"); continue; }
                await FileImportProtocol.ReceiveAsync(pipe, accept, timeout.Token,
                    accepted => diagnostic?.Invoke("accepted-" + accepted));
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or DecoderFallbackException or UnauthorizedAccessException)
            {
                diagnostic?.Invoke("server-" + ex.GetType().Name);
                try { await Task.Delay(100, stop.Token); } catch (OperationCanceledException) { break; }
            }
        }
    }

    public static async Task<bool> ForwardAsync(string path, CancellationToken cancellationToken = default, string? testPipeName = null, Action<string>? diagnostic = null)
    {
        if (!FileImportPath.TryNormalize(path, out string normalized)) return false;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var pipe = new NamedPipeClientStream(".", testPipeName ?? PipeName(), PipeDirection.InOut,
                PipeOptions.Asynchronous);
            await pipe.ConnectAsync(timeout.Token);
            if (!IsOwnedByCurrentUser(pipe) || !SameSession(pipe.SafePipeHandle, false)) { diagnostic?.Invoke("client-session"); return false; }
            bool accepted = await FileImportProtocol.SendAsync(pipe, normalized, timeout.Token);
            diagnostic?.Invoke("response-" + (accepted ? 1 : 0));
            return accepted;
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
        { diagnostic?.Invoke(ex.GetType().Name); return false; }
    }

    public void Dispose()
    {
        lock (lifecycle)
        {
            if (disposed) return;
            disposed = true;
            stop.Cancel();
            if (server == null)
                stop.Dispose();
            else
                _ = server.ContinueWith(_ => stop.Dispose(), CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }
}
