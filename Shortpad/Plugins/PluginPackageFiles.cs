using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Shortpad.Helpers.Platform;
using Shortpad.Managers;

namespace Shortpad.Plugins;

internal static class PluginPackageFiles
{
    internal static string DestinationFor(string source) =>
        Path.Combine(AppPathHelper.PluginFolder, Path.GetFileName(source));

    internal static void Install(string source, bool overwrite)
    {
        // 只复制用户选择的托管 DLL，不加载程序集或执行构造函数。
        using (var stream = File.OpenRead(source))
        using (var pe = new PEReader(stream))
            if (!pe.HasMetadata || !pe.GetMetadataReader().IsAssembly)
                throw new InvalidDataException("所选文件不是托管程序集。");

        string destination = DestinationFor(source);
        var store = PluginAvailabilityStore.Current;
        store.GetKey(destination);
        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase)) return;
        Directory.CreateDirectory(AppPathHelper.PluginFolder);
        string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool wasEnabled = store.IsEnabled(destination);
        try
        {
            File.Copy(source, temp);
            store.SetEnabled(destination, false);
            try
            {
                ActionManager.SharedModuleLoader.UnloadPluginFile(destination);
                File.Move(temp, destination, overwrite);
            }
            finally { if (wasEnabled) store.SetEnabled(destination, true); }
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static void Uninstall(string path)
    {
        var store = PluginAvailabilityStore.Current;
        store.GetKey(path);
        store.SetEnabled(path, false);
        ActionManager.SharedModuleLoader.UnloadPluginFile(path);
        File.Delete(path);
        // 保留插件数据及禁用记录，避免同名重装后意外启用。
    }
}
