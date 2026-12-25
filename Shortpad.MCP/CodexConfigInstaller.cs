using System.Text;
using System.Text.Json;
using Tomlyn;
using Tomlyn.Model;

namespace Shortpad.Mcp;

public sealed record CodexInstallResult(string Code, string Message)
{
    public bool Success => Code == "registered";
}

public static class CodexConfigInstaller
{
    public const string TokenVariable = "SHORTPAD_MCP_TOKEN";
    private const string Begin = "# >>> Shortpad managed MCP >>>";
    private const string End = "# <<< Shortpad managed MCP <<<";
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string ConfigPath()
    {
        string? home = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (string.IsNullOrWhiteSpace(home))
            home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
        return Path.Combine(Path.GetFullPath(home), "config.toml");
    }

    // Only our own exact, trailing block can be replaced. All other same-name entries
    // are left for manual resolution, including dotted and inline TOML definitions.
    internal static string Merge(string original, int port, bool token)
    {
        if (port is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        var model = Toml.ToModel(original);
        int start = original.IndexOf(Begin, StringComparison.Ordinal);
        if (start >= 0)
        {
            if (original.IndexOf(Begin, start + Begin.Length, StringComparison.Ordinal) >= 0)
                throw new InvalidDataException("重复的 Shortpad 管理区块。");
            string block = original[start..].Replace("\r\n", "\n");
            string[] lines = block.TrimEnd('\n').Split('\n');
            if ((start > 0 && original[start - 1] != '\n') || lines.Length is < 4 or > 5 ||
                lines[0] != Begin || lines[1] != "[mcp_servers.shortpad]" ||
                !System.Text.RegularExpressions.Regex.IsMatch(lines[2], "^url = \"http://127[.]0[.]0[.]1:[0-9]{4,5}/mcp\"$") ||
                lines[^1] != End || (lines.Length == 5 && lines[3] != "bearer_token_env_var = \"" + TokenVariable + "\""))
                throw new InvalidDataException("Shortpad 管理区块已被修改，请手动检查。");
            original = original[..start];
            model = Toml.ToModel(original);
        }
        if (model.TryGetValue("mcp_servers", out object? servers))
        {
            if (servers is not TomlTable table || table.ContainsKey("shortpad"))
                throw new InvalidDataException("已有同名或不支持的 MCP 配置，请手动检查。");
        }
        string newline = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        string blockText = Begin + newline + "[mcp_servers.shortpad]" + newline +
            "url = " + JsonSerializer.Serialize($"http://127.0.0.1:{port}/mcp") + newline +
            (token ? "bearer_token_env_var = \"" + TokenVariable + "\"" + newline : "") + End + newline;
        string merged = original + (original.Length == 0 || original.EndsWith('\n') ? "" : newline) +
            (original.Length == 0 ? "" : newline) + blockText;
        _ = Toml.ToModel(merged);
        return merged;
    }

    internal static string WriteConfig(string path, int port, bool token, Action? beforeReplace = null)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        // A cooperating installer lock prevents two Shortpad instances writing together.
        using var gate = new FileStream(path + ".shortpad.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        bool exists = File.Exists(path);
        byte[] original = exists ? File.ReadAllBytes(path) : [];
        bool bom = original.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf });
        string text = Utf8.GetString(original, bom ? 3 : 0, original.Length - (bom ? 3 : 0));
        string merged = Merge(text, port, token);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        string backup = path + ".shortpad-" + Guid.NewGuid().ToString("N") + ".bak";
        try
        {
            byte[] bytes = Utf8.GetBytes(merged);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (bom) stream.Write(new byte[] { 0xef, 0xbb, 0xbf });
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            beforeReplace?.Invoke();
            if (File.Exists(path) != exists || (exists && !File.ReadAllBytes(path).AsSpan().SequenceEqual(original)))
                throw new IOException("配置已被其他程序修改，请重试。");
            if (exists) File.Replace(temp, path, backup);
            else File.Move(temp, path);
            try
            {
                string actual = File.ReadAllText(path, Utf8);
                if (actual != merged) throw new IOException("写入后复验失败。");
                _ = Toml.ToModel(actual);
            }
            catch
            {
                if (exists && File.Exists(backup)) File.Copy(backup, path, overwrite: true);
                throw;
            }
            return exists ? backup : "";
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public static Task<CodexInstallResult> InstallAsync(int port, string? token, bool allowUserEnvironment,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            bool needsToken = !string.IsNullOrWhiteSpace(token);
            if (needsToken && !allowUserEnvironment)
                return new CodexInstallResult("consent_required", "需要确认保存当前用户的令牌环境变量。");
            string? previous = null;
            bool changed = false;
            try
            {
                string path = ConfigPath();
                // Validate conflicts before changing the user environment.
                _ = Merge(File.Exists(path) ? File.ReadAllText(path) : "", port, needsToken);
                if (needsToken)
                {
                    previous = Environment.GetEnvironmentVariable(TokenVariable, EnvironmentVariableTarget.User);
                    Environment.SetEnvironmentVariable(TokenVariable, token!.Trim(), EnvironmentVariableTarget.User);
                    changed = true;
                }
                ct.ThrowIfCancellationRequested();
                WriteConfig(path, port, needsToken);
                return new CodexInstallResult("registered", needsToken
                    ? "已注册。令牌已保存到当前用户环境变量，请完全退出并重新打开 Codex 后检查连接。"
                    : "已注册，请在 Codex 中刷新连接或重新打开 Codex。");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or Tomlyn.TomlException or OperationCanceledException or ArgumentException)
            {
                if (changed)
                {
                    try { Environment.SetEnvironmentVariable(TokenVariable, previous, EnvironmentVariableTarget.User); }
                    catch { return new CodexInstallResult("rollback_failed", "配置失败，令牌环境变量恢复失败，请手动检查。"); }
                }
                return new CodexInstallResult("install_failed", ex is InvalidDataException ? ex.Message :
                    "配置无效、被占用或写入失败。原配置已保留，请检查后重试。");
            }
        }, ct);
    }
}
