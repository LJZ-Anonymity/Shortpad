using System.Diagnostics;
using System.Security.Cryptography;

namespace Shortpad.Platform.Plugins;

public static class PluginHostLaunch
{
    public static string CreatePortablePipeName() => "sp-" + Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))
        .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static ProcessStartInfo CreateStartInfo(string hostPath, string modulePath, string pipeName,
        string pluginRoot, string dataRoot, string? hash = null, string? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hostPath);
        if ((hash is null) != (id is null) || hash is not null &&
            (hash.Length != 64 || !hash.All(Uri.IsHexDigit) || string.IsNullOrWhiteSpace(id)))
            throw new ArgumentException("验证指纹和插件身份必须同时提供且有效。");

        var start = new ProcessStartInfo
        {
            FileName = hostPath,
            UseShellExecute = false,
            CreateNoWindow = false,
            WorkingDirectory = Path.GetDirectoryName(hostPath) ?? AppContext.BaseDirectory
        };
        foreach (string arg in new[] { modulePath, pipeName, pluginRoot, dataRoot })
            start.ArgumentList.Add(arg);
        if (hash is not null)
        {
            start.ArgumentList.Add("--verified-sha256");
            start.ArgumentList.Add(hash);
            start.ArgumentList.Add(id!);
        }
        return start;
    }
}
