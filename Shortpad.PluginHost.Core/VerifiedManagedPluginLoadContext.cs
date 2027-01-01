using System.Reflection;
using System.Runtime.Loader;
using Shortpad.Contracts.Plugins;

namespace Shortpad.PluginHost.Core;

// 只解析宿主指定的框架目录和共享契约；插件本机库策略由平台宿主提供。
public class VerifiedManagedPluginLoadContext : AssemblyLoadContext
{
    private readonly Dictionary<string, (AssemblyName Name, string Path)> trusted = new(StringComparer.OrdinalIgnoreCase);
    private static StringComparison PathComparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public VerifiedManagedPluginLoadContext(IEnumerable<string> frameworkDirectories) : base(isCollectible: true)
    {
        var directories = frameworkDirectories.Select(Path.GetFullPath).ToArray();
        string contract = typeof(IPluginModule).Assembly.Location;
        var paths = ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(p => directories.Any(d => string.Equals(Path.GetDirectoryName(p), d, PathComparison)))
            .Append(contract);
        foreach (string path in paths)
        {
            var name = AssemblyName.GetAssemblyName(path);
            if (name.Name is not null) trusted[name.Name] = (name, path);
        }
    }

    public bool CanResolve(AssemblyName name) => name.Name is not null &&
        trusted.TryGetValue(name.Name, out var entry) &&
        string.Equals(name.FullName, entry.Name.FullName, StringComparison.OrdinalIgnoreCase);

    protected override Assembly? Load(AssemblyName name)
    {
        if (!CanResolve(name)) throw new FileLoadException("插件依赖未受信任。", name.FullName);
        var entry = trusted[name.Name!];
        var contract = typeof(IPluginModule).Assembly;
        if (string.Equals(entry.Path, contract.Location, PathComparison)) return contract;
        var assembly = Default.LoadFromAssemblyPath(entry.Path);
        if (!string.Equals(assembly.Location, entry.Path, PathComparison))
            throw new FileLoadException("插件依赖解析路径不匹配。", name.FullName);
        return assembly;
    }

    protected override nint LoadUnmanagedDll(string name) =>
        throw new DllNotFoundException("不允许加载插件本机依赖。");
}
