using System.IO;
using System.Security.Cryptography;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Plugins;
using Shortpad.Helpers.Platform;
using Shortpad.Managers;
using Shortpad.Plugins.Marketplace;

namespace Shortpad.Plugins;

internal static class LocalPluginInspector
{
    internal static Task<(string Path, ModuleMetadata Metadata)> InspectAsync(string selected) => Task.Run(() =>
    {
        string source = Path.GetFullPath(selected);
        if (!File.Exists(source) || !string.Equals(Path.GetExtension(source), ".dll", StringComparison.OrdinalIgnoreCase))
            throw new FileNotFoundException("未找到插件 DLL。", source);

        string root = Path.GetFullPath(AppPathHelper.PluginFolder).TrimEnd(Path.DirectorySeparatorChar);
        string destination = source;
        bool copied = false;
        byte[]? sourceHash = null;
        if (!string.Equals(Path.GetDirectoryName(source)?.TrimEnd(Path.DirectorySeparatorChar), root, StringComparison.OrdinalIgnoreCase))
        {
            var manifest = PluginManifestReader.Read(source);
            string? installed = manifest is null ? null : MarketInstaller.FindInstalled(manifest.Id);
            destination = installed ?? PluginPackageFiles.DestinationFor(source);
            using (var stream = File.OpenRead(source)) sourceHash = SHA256.HashData(stream);
            if (File.Exists(destination))
            {
                using var stream = File.OpenRead(destination);
                if (!CryptographicOperations.FixedTimeEquals(sourceHash, SHA256.HashData(stream)))
                    throw new IOException("插件目录中已有不同版本或同名文件，请先在插件管理中处理。");
            }
            else
            {
                PluginPackageFiles.Install(source, overwrite: false);
                copied = true;
            }
        }

        try
        {
            if (!PluginAvailabilityStore.Current.IsEnabled(destination))
                throw new UnauthorizedAccessException("此插件已禁用，请先在插件管理中启用。");
            return (destination, ActionManager.SharedModuleLoader.InspectPluginFile(destination));
        }
        catch
        {
            if (copied && sourceHash is not null && File.Exists(destination))
            {
                try
                {
                    using var stream = File.OpenRead(destination);
                    if (CryptographicOperations.FixedTimeEquals(sourceHash, SHA256.HashData(stream)))
                    {
                        stream.Dispose();
                        File.Delete(destination);
                    }
                }
                catch (IOException) { }
            }
            throw;
        }
    });
}
