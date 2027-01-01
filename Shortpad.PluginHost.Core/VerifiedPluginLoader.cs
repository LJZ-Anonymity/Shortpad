using System.Reflection;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Plugins;

namespace Shortpad.PluginHost.Core;

public sealed class VerifiedPluginLoadException(string message, string code, Exception? inner = null)
    : Exception(message, inner)
{
    public string Code { get; } = code;
}

public static class VerifiedPluginLoader
{
    public static IPluginModule Load(string path, string root, string sha256, string expectedId, VerifiedManagedPluginLoadContext context)
    {
        if (!Path.IsPathFullyQualified(path) || !Path.IsPathFullyQualified(root))
            throw new VerifiedPluginLoadException("插件路径必须为绝对路径。", "ERR_PATH_OUTSIDE_ROOT");
        string relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(path));
        if (relative == "." || Path.IsPathRooted(relative) || relative == ".." ||
            relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new VerifiedPluginLoadException("插件路径不在根目录内。", "ERR_PATH_OUTSIDE_ROOT");
        if (!HostProtocol.IsValidPluginId(expectedId))
            throw new VerifiedPluginLoadException("插件授权身份无效。", HostProtocol.ErrorInvalidPluginId);

        var image = VerifiedPluginImage.Read(path, sha256, context.CanResolve);
        if (!string.Equals(image.PluginId, expectedId, StringComparison.Ordinal))
            throw new VerifiedPluginLoadException("插件元数据身份与授权不匹配。", "ERR_LOAD_FAILED");

        Type[] types;
        try
        {
            using var stream = image.OpenRead();
            var assembly = context.LoadFromStream(stream);
            types = assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract &&
                typeof(IPluginModule).IsAssignableFrom(t)).ToArray();
        }
        catch (ReflectionTypeLoadException ex)
        {
            throw new VerifiedPluginLoadException("插件类型加载失败。", "ERR_TYPE_LOAD", ex);
        }

        if (types.Length != 1)
            throw new VerifiedPluginLoadException("插件必须包含一个模块实现。", "ERR_NO_IMPLEMENTATION");

        IPluginModule module;
        try
        {
            module = (IPluginModule)(Activator.CreateInstance(types[0]) ??
                throw new InvalidOperationException("无法创建插件模块。"));
        }
        catch (Exception ex)
        {
            throw new VerifiedPluginLoadException("无法实例化插件模块。", "ERR_INSTANTIATION", ex);
        }

        if (!HostProtocol.IsValidPluginId(module.Id))
            throw new VerifiedPluginLoadException("插件身份无效。", HostProtocol.ErrorInvalidPluginId);
        if (!string.Equals(module.Id, expectedId, StringComparison.Ordinal))
            throw new VerifiedPluginLoadException("插件身份与授权不匹配。", "ERR_LOAD_FAILED");
        if (module.MinHostApiVersion > HostProtocol.Version)
            throw new VerifiedPluginLoadException("插件要求更高版本的宿主 API。", HostProtocol.ErrorHostApiTooOld);
        return module;
    }
}
