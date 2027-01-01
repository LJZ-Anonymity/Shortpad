using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Shortpad.Contracts.Plugins;
using Shortpad.PluginHost.Core;

namespace Shortpad.PluginHost;

// 限制常规程序集解析；显式信任的插件代码仍以用户权限运行。
internal sealed class VerifiedPluginLoadContext : VerifiedManagedPluginLoadContext
{
    internal VerifiedPluginLoadContext() : base(new[]
    {
        Path.GetDirectoryName(typeof(object).Assembly.Location)!,
        Path.GetDirectoryName(typeof(Application).Assembly.Location)!
    }) { }

    protected override nint LoadUnmanagedDll(string name)
    {
        if (!OperatingSystem.IsWindows() || !PluginSystemImports.IsSystemLibrary(name))
            throw new DllNotFoundException("不允许加载插件本机依赖。");
        string directory = Environment.SystemDirectory;
        if (!Path.IsPathFullyQualified(directory)) throw new DllNotFoundException("无法定位 Windows 系统目录。");
        return NativeLibrary.Load(Path.Combine(directory, name.ToLowerInvariant()));
    }
}
