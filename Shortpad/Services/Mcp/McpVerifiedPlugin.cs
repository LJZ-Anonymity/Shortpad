using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Models;
using Shortpad.Contracts.Plugins;
using Shortpad.Managers;

namespace Shortpad.Services.Mcp;

internal sealed record McpVerifiedPlugin(string Path, string Id, string Hash);

internal static class McpPluginVerification
{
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
        if (data.ActionType != ActionType.LoadPlugin || string.IsNullOrWhiteSpace(data.Location)) return null;
        try
        {
            string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "Extensions"));
            string path = Path.GetFullPath(data.Location);
            if (!Path.IsPathFullyQualified(data.Location) || !path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Path.GetExtension(path), ".dll", StringComparison.OrdinalIgnoreCase)) return null;
            for (string? p = path; p is not null; p = Path.GetDirectoryName(p))
            {
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return null;
                if (string.Equals(p, root, StringComparison.OrdinalIgnoreCase)) break;
            }
            string? id = ActionManager.SharedModuleLoader.TryGetCachedMetadata(path)?.Id
                ?? McpRuntimeState.GetGrantedPluginId(data.ActionUid);
            if (!HostProtocol.IsValidPluginId(id)) return null;
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length <= 0 || file.Length > 64 * 1024 * 1024) return null;
            string hash = Convert.ToHexString(SHA256.HashData(file));
            _ = VerifiedPluginImage.Read(path, hash, name => name.FullName is { } full && TrustedNames.Value.Contains(full));
            return new(path, id!, hash);
        }
        catch (Exception) { return null; }
    }
}
