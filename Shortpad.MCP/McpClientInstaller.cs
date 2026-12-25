using System.Diagnostics;
using System.Text;

namespace Shortpad.Mcp;

public static class McpClientInstaller
{
    public static bool IsClaudeAvailable()
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        return (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(folder => new[] { "claude.exe", "claude.cmd", "claude.bat" }
                .Any(name => File.Exists(Path.Combine(folder.Trim('"'), name))));
    }

    public static async Task<string> AddAsync(string client, int port, string? token, CancellationToken ct)
    {
        if (port is < 1024 or > 65535 || client != "Codex")
            return "客户端或端口无效。";
        bool hasToken = !string.IsNullOrWhiteSpace(token);
        if (client == "Codex" && hasToken &&
            Environment.GetEnvironmentVariable("SHORTPAD_MCP_TOKEN") != token!.Trim())
            return "请先在 Codex 和 Shortpad 的运行环境中设置与访问令牌一致的 SHORTPAD_MCP_TOKEN。";

        // PowerShell resolves both executable and npm command shims. Only fixed arguments
        // are placed in the script. The secret is passed through the child environment.
        string url = $"http://127.0.0.1:{port}/mcp";
        string script = $"& codex mcp add shortpad --url '{url}'" +
            (hasToken ? " --bearer-token-env-var SHORTPAD_MCP_TOKEN" : "");
        script = "$ErrorActionPreference = 'Stop'; if (-not (Get-Command " +
            (client == "Codex" ? "codex" : "claude") +
            " -ErrorAction SilentlyContinue)) { [Console]::Error.WriteLine('SHORTPAD_CLI_NOT_FOUND'); exit 1 }; try { " +
            script + "; exit $LASTEXITCODE } catch { [Console]::Error.WriteLine('SHORTPAD_CLI_EXCEPTION'); exit 1 }";
        var info = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-NonInteractive");
        info.ArgumentList.Add("-EncodedCommand");
        info.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var process = Process.Start(info);
            if (process is null) return "无法启动客户端命令。";
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                return "添加操作已取消或超时，请检查客户端配置。";
            }
            await Task.WhenAll(stdout, stderr);
            if (process.ExitCode == 0) return "已添加 Shortpad 连接。";
            string diagnostic = await stderr;
            if (diagnostic.Contains("SHORTPAD_CLI_NOT_FOUND", StringComparison.Ordinal))
                return "找不到客户端 CLI。请确认已安装，并让 Shortpad 继承包含 CLI 的 PATH。";
            if (diagnostic.Contains("already exists", StringComparison.OrdinalIgnoreCase))
                return "客户端已有名为 shortpad 的配置，请先检查现有连接。";
            return $"客户端命令执行失败，退出码 {process.ExitCode}。请在终端运行复制的命令查看原因。";
        }
        catch (Exception) { return "无法完成添加，请检查客户端 CLI 是否可用。"; }
    }
}
