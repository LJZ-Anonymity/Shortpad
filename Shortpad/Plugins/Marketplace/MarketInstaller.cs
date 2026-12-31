using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Plugins;
using Shortpad.Helpers.Platform;
using System.Windows;

namespace Shortpad.Plugins.Marketplace;

/// <summary>
/// 插件市场包的下载、校验、安装和回滚。
/// 所有进入插件目录的文件都必须先通过索引大小/SHA-256 与身份校验。
/// </summary>
internal static class MarketInstaller
{
    internal static Dictionary<string, string?> ReadInstalledVersions()
    {
        var versions = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string root = AppPathHelper.PluginFolder;
        if (!Directory.Exists(root)) return versions;
        foreach (string file in Directory.EnumerateFiles(root, "*.dll"))
        {
            PluginManifest? manifest;
            try { manifest = PluginManifestReader.Read(file); }
            catch (Exception ex) when (ex is IOException or BadImageFormatException or ArgumentException) { continue; }
            if (manifest is null) continue;
            // 重复身份无法确定应更新哪个文件。
            if (!versions.TryAdd(manifest.Id, manifest.Version)) versions[manifest.Id] = null;
        }
        return versions;
    }

    // 仅信任 .NET 运行时/WPF 与 Shortpad.Contracts 的程序集引用，插件不得夹带其他依赖。
    private static readonly Lazy<HashSet<string>> Trusted = new(() =>
    {
        string core = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string desktop = Path.GetDirectoryName(typeof(Application).Assembly.Location)!;
        return ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(p => string.Equals(Path.GetDirectoryName(p), core, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetDirectoryName(p), desktop, StringComparison.OrdinalIgnoreCase))
            .Append(typeof(IPluginModule).Assembly.Location)
            .Select(p => AssemblyName.GetAssemblyName(p).FullName!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    });

    internal static string? FindInstalled(string id)
    {
        // 同一 ID 出现多个已安装文件时拒绝继续，避免市场更新覆盖错误的插件。
        string root = AppPathHelper.PluginFolder;
        if (!Directory.Exists(root)) return null;
        string? found = null;
        foreach (var file in Directory.EnumerateFiles(root, "*.dll"))
        {
            PluginManifest? manifest;
            try { manifest = PluginManifestReader.Read(file); }
            catch (Exception ex) when (ex is IOException or BadImageFormatException or ArgumentException) { continue; }
            if (!string.Equals(manifest?.Id, id, StringComparison.OrdinalIgnoreCase)) continue;
            if (found is not null) throw new InvalidOperationException("发现多个相同 ID 的本地插件，请先处理重复项。");
            found = file;
        }
        return found;
    }

    internal static async Task InstallAsync(MarketEntry entry, CancellationToken token)
    {
        // 先核对下载内容与市场索引一致，再写入临时目录做程序集和清单校验。
        byte[] bytes = await MarketCatalog.DownloadPackageAsync(entry.Release, token);
        if (bytes.LongLength != entry.Release.Size ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(entry.Release.Sha256)))
            throw new InvalidDataException("下载文件大小或 SHA-256 与索引不一致。");

        string temp = Path.Combine(Path.GetTempPath(), "Shortpad-market-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            string? installed = FindInstalled(entry.Plugin.Id);
            string filename = installed is null ? entry.Plugin.Id + ".dll" : Path.GetFileName(installed);
            string staged = Path.Combine(temp, filename);
            await File.WriteAllBytesAsync(staged, bytes, token);
            await MarketProvenanceVerifier.VerifyAsync(staged, entry, token);
            var image = VerifiedPluginImage.Read(staged, entry.Release.Sha256,
                name => name.FullName is { } full && Trusted.Value.Contains(full));
            var manifest = PluginManifestReader.Read(staged);
            string expectedVersion = entry.Release.Version.Split('-')[0];
            // 程序集内嵌 ID、清单 ID/版本/宿主 API 都必须与市场索引吻合。
            if (!string.Equals(image.PluginId, entry.Plugin.Id, StringComparison.Ordinal) ||
                manifest is null || manifest.Id != entry.Plugin.Id ||
                manifest.Version != expectedVersion || manifest.MinHostApiVersion != entry.Release.MinHostApi ||
                manifest.MinHostApiVersion > HostProtocol.Version)
                throw new InvalidDataException("插件清单、身份或宿主版本与市场索引不一致。");

            string destination = PluginPackageFiles.DestinationFor(staged);
            if (File.Exists(destination) && installed is null)
                throw new IOException("目标文件名已被其他插件占用。");
            if (installed is not null)
            {
                // 覆盖安装前保留旧文件，安装失败时仍可供 RestorePreviousAsync 恢复。
                string backupDir = Path.Combine(AppPathHelper.AppDataRoot, "MarketBackups", entry.Plugin.Id,
                    DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(backupDir);
                File.Copy(installed, Path.Combine(backupDir, filename));
            }
            token.ThrowIfCancellationRequested();
            await Task.Run(() => PluginPackageFiles.Install(staged, overwrite: installed is not null), token);
        }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true); }
    }

    internal static bool HasBackup(string id)
    {
        if (!HostProtocol.IsValidPluginId(id)) return false;
        string root = Path.Combine(AppPathHelper.AppDataRoot, "MarketBackups", id);
        return Directory.Exists(root) && Directory.EnumerateDirectories(root)
            .Any(dir => Directory.EnumerateFiles(dir, "*.dll").Any());
    }

    internal static async Task RestorePreviousAsync(string id, MarketEntry[] allowedEntries, CancellationToken token)
    {
        if (!HostProtocol.IsValidPluginId(id)) throw new InvalidDataException("插件 ID 无效。");
        string root = Path.Combine(AppPathHelper.AppDataRoot, "MarketBackups", id);
        var latest = Directory.Exists(root)
            ? Directory.EnumerateDirectories(root).OrderByDescending(p => p, StringComparer.Ordinal).FirstOrDefault()
            : null;
        if (latest is null) throw new FileNotFoundException("没有可恢复的备份。");
        var files = Directory.GetFiles(latest, "*.dll");
        if (files.Length != 1) throw new InvalidDataException("备份文件无效。");
        string backup = files[0];
        string hash;
        using (var stream = File.OpenRead(backup))
        {
            if (stream.Length > MarketCatalog.MaxPackageBytes) throw new InvalidDataException("备份过大。");
            hash = Convert.ToHexString(SHA256.HashData(stream));
        }
        var trustedEntry = allowedEntries.FirstOrDefault(e => string.Equals(e.Plugin.Id, id, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Release.Sha256, hash, StringComparison.OrdinalIgnoreCase));
        if (trustedEntry is null)
            // 只允许恢复到当前索引中仍被信任且未被撤销的版本。
            throw new InvalidDataException("备份版本不在当前可信索引中或已被撤销。");
        await MarketProvenanceVerifier.VerifyAsync(backup, trustedEntry, token);
        var image = VerifiedPluginImage.Read(backup, hash, name => name.FullName is { } full && Trusted.Value.Contains(full));
        var manifest = PluginManifestReader.Read(backup);
        if (image.PluginId != id || manifest?.Id != id || manifest.MinHostApiVersion > HostProtocol.Version)
            throw new InvalidDataException("备份身份或宿主版本不匹配。");
        string? installed = FindInstalled(id);
        string destination = PluginPackageFiles.DestinationFor(backup);
        if (installed is not null && !string.Equals(installed, destination, StringComparison.OrdinalIgnoreCase) ||
            installed is null && File.Exists(destination))
            throw new IOException("目标插件文件存在冲突。");
        token.ThrowIfCancellationRequested();
        await Task.Run(() => PluginPackageFiles.Install(backup, overwrite: installed is not null), token);
        File.Delete(backup);
        try { Directory.Delete(latest, recursive: false); }
        catch (IOException) { }
    }
}
