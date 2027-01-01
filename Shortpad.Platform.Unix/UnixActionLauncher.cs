using System.Diagnostics;
using Shortpad.Contracts.Launching;

namespace Shortpad.Platform.Unix;

internal enum UnixDesktop { Linux, MacOS }

public sealed class UnixActionLauncher : IActionLauncher
{
    public async Task<LaunchResult> LaunchAsync(LaunchRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
            return LaunchResult.Fail("当前系统不支持 Unix 启动器。");

        try
        {
            await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var desktop = OperatingSystem.IsMacOS() ? UnixDesktop.MacOS : UnixDesktop.Linux;
                var info = UnixLaunchPlan.Create(request, desktop, IsExecutable, File.Exists, Directory.Exists, FindOnPath);
                ct.ThrowIfCancellationRequested();
                using var process = Process.Start(info) ?? throw new InvalidOperationException("启动进程失败。");
            }, ct);
            return LaunchResult.Ok();
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return LaunchResult.Fail(ex.Message);
        }
    }

    private static bool IsExecutable(string path)
    {
        if (OperatingSystem.IsWindows() || !File.Exists(path)) return false;
        var mode = File.GetUnixFileMode(path);
        return (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
    }

    private static string? FindOnPath(string name)
    {
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (!Path.IsPathFullyQualified(directory)) continue;
            string path = Path.Combine(directory, name);
            if (IsExecutable(path)) return path;
        }
        return null;
    }
}
