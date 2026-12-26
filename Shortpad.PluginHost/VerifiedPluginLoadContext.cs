using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Runtime.InteropServices;
using System.Windows;
using Shortpad.Contracts.Plugins;

namespace Shortpad.PluginHost;

// Restricts normal assembly resolution. Explicitly trusted plugin code still runs with user privileges.
internal sealed class VerifiedPluginLoadContext : AssemblyLoadContext
{
    private readonly Dictionary<string, (AssemblyName Name, string Path)> trusted = new(StringComparer.OrdinalIgnoreCase);

    internal VerifiedPluginLoadContext() : base(isCollectible: true)
    {
        string core = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string desktop = Path.GetDirectoryName(typeof(Application).Assembly.Location)!;
        string contract = typeof(IPluginModule).Assembly.Location;
        var paths = ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(p => string.Equals(Path.GetDirectoryName(p), core, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetDirectoryName(p), desktop, StringComparison.OrdinalIgnoreCase))
            .Append(contract);
        foreach (string path in paths)
        {
            var name = AssemblyName.GetAssemblyName(path);
            if (name.Name is not null) trusted[name.Name] = (name, path);
        }
    }

    internal bool CanResolve(AssemblyName name) => name.Name is not null &&
        trusted.TryGetValue(name.Name, out var entry) &&
        string.Equals(name.FullName, entry.Name.FullName, StringComparison.OrdinalIgnoreCase);

    protected override Assembly? Load(AssemblyName name)
    {
        if (!CanResolve(name)) throw new FileLoadException("插件依赖未受信任。", name.FullName);
        var entry = trusted[name.Name!];
        var assembly = Default.LoadFromAssemblyPath(entry.Path);
        if (!string.Equals(assembly.Location, entry.Path, StringComparison.OrdinalIgnoreCase))
            throw new FileLoadException("插件依赖解析路径不匹配。", name.FullName);
        return assembly;
    }

    protected override nint LoadUnmanagedDll(string name)
    {
        if (!OperatingSystem.IsWindows() || !PluginSystemImports.IsSystemLibrary(name))
            throw new DllNotFoundException("不允许加载插件本机依赖。");
        string directory = Environment.SystemDirectory;
        if (!Path.IsPathFullyQualified(directory)) throw new DllNotFoundException("无法定位 Windows 系统目录。");
        return NativeLibrary.Load(Path.Combine(directory, name.ToLowerInvariant()));
    }
}
