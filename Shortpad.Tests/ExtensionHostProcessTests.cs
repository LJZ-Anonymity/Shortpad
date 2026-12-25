using System.Diagnostics;
using System.IO;
using Xunit;
using Shortpad.Contracts.Constants;

namespace Shortpad.Tests;

/// <summary>
/// 扩展宿主进程的启动参数与退出码回归。
/// 只验证不依赖管道连接的失败路径：参数错误、模块缺失、配置非法。
/// </summary>
[Trait("Category", "Host")]
public class ExtensionHostProcessTests
{
    private static string? FindHostExecutable()
    {
        string bundled = Path.Combine(AppContext.BaseDirectory, HostProtocol.HostExecutableName);
        if (File.Exists(bundled)) return bundled;

        // 从测试输出目录向上找到仓库根，再定位 Release/Debug 下的宿主
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 6 && dir is not null; i++)
        {
            foreach (string config in new[] { "Release", "Debug" })
            {
                string candidate = Path.Combine(dir, "Shortpad.ExtensionHost", "bin", config,
                    "net10.0-windows10.0.17763.0", HostProtocol.HostExecutableName);
                if (File.Exists(candidate)) return candidate;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }

        return null;
    }

    private static (int ExitCode, string Output) Run(params string[] args)
    {
        string exe = FindHostExecutable()
            ?? throw new InvalidOperationException("未找到 Shortpad.ExtensionHost.exe，请先构建解决方案。");

        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string arg in args) psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        if (!process.WaitForExit(30_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("ExtensionHost 未在 30 秒内退出。");
        }

        return (process.ExitCode, output);
    }

    private static string TempRoot(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), "shortpad-host-tests", name, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void MissingArguments_ExitWithUsageError()
    {
        var (exitCode, _) = Run();

        Assert.Equal(1, exitCode); // 参数不足
    }

    [Fact]
    public void RelativeExtensionRoot_IsRejected()
    {
        string root = TempRoot("relative");

        var (exitCode, _) = Run(
            Path.Combine(root, "Any.dll"), "pipe", "relative-path", Path.Combine(root, "data"));

        Assert.Equal(1, exitCode); // 扩展根目录必须是绝对路径
    }

    [Fact]
    public void MissingModule_ExitWithLoadFailure()
    {
        string root = TempRoot("missing");

        var (exitCode, _) = Run(
            Path.Combine(root, "NoSuchExtension.dll"), "pipe", root, Path.Combine(root, "data"));

        Assert.Equal(2, exitCode); // 模块加载失败
    }
}
