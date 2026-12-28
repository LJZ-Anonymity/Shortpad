using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Models;
using Shortpad.Contracts.Plugins;
using Shortpad.Managers;
using Shortpad.Plugins;

namespace Shortpad.Services.Mcp;

internal sealed record McpVerifiedPlugin(string Path, string Id, string Hash);

/// <summary>
/// 对本地 LoadPlugin 动作进行只读校验，返回插件路径、可信 ID 与内容哈希。
/// 校验失败一律返回 null，不回退到未经验证的路径。
/// </summary>
internal static class McpPluginVerification
{
    // 只允许引用 .NET 运行时、WPF 与 Shortpad.Contracts 提供的程序集名。
    private static readonly Lazy<HashSet<string>> TrustedNames = new(() =>
    {
        string core = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        string desktop = Path.GetDirectoryName(typeof(Application).Assembly.Location)!;
        string contract = typeof(IPluginModule).Assembly.Location;
        return ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(p => string.Equals(Path.GetDirectoryName(p), core, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetDirectoryName(p), desktop, StringComparison.OrdinalIgnoreCase))
            .Append(contract).Select(p => AssemblyName.GetAssemblyName(p).FullName!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    });

    internal static McpVerifiedPlugin? Describe(ButtonData data)
    {
        // LoadPlugin 动作只接受路径本身，不能夹带参数或额外数据。
        if (data.ActionType != ActionType.LoadPlugin || string.IsNullOrWhiteSpace(data.Location) ||
            !string.IsNullOrEmpty(data.Data1) || !string.IsNullOrEmpty(data.Data2) || !string.IsNullOrEmpty(data.Data3)) return null;
        try
        {
            string root = Path.GetFullPath(Shortpad.Helpers.Platform.AppPathHelper.PluginFolder);
            string path = Path.GetFullPath(data.Location);
            if (!Path.IsPathFullyQualified(data.Location) || !path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetExtension(path), ".dll", StringComparison.OrdinalIgnoreCase)) return null;
            if (!PluginAvailabilityStore.Current.IsEnabled(path)) return null;
            // 逐级拒绝重解析点，防止符号链接把路径带出插件目录。
            for (string? p = path; p is not null; p = Path.GetDirectoryName(p))
            {
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return null;
                if (string.Equals(p, root, StringComparison.OrdinalIgnoreCase)) break;
            }
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            // 限制插件体积并按其当前内容计算哈希，后续授权与加载均以此为准。
            if (file.Length <= 0 || file.Length > 64 * 1024 * 1024) return null;
            string hash = Convert.ToHexString(SHA256.HashData(file));
            var image = VerifiedPluginImage.Read(path, hash, name => name.FullName is { } full && TrustedNames.Value.Contains(full));
            string? id = image.PluginId;
            if (!HostProtocol.IsValidPluginId(id)) return null;
            return new(path, id!, hash);
        }
        catch (Exception) { return null; }
    }
}
