using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace Shortpad.Plugins.Marketplace;

internal static partial class MarketProvenanceVerifier
{
    [GeneratedRegex(@"^https://github\.com/([A-Za-z0-9-]+)/([A-Za-z0-9_.-]+)$")]
    private static partial Regex RepositoryPattern();

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+$")]
    private static partial Regex TagPattern();

    internal static string[] VerificationArguments(string file, MarketEntry entry)
    {
        var repo = RepositoryPattern().Match(entry.Plugin.Repository);
        if (!repo.Success || repo.Groups[2].Value is "." or ".." ||
            !Uri.TryCreate(entry.Release.Url, UriKind.Absolute, out var asset))
            throw new InvalidDataException("插件发布来源无效。");
        string owner = repo.Groups[1].Value, name = repo.Groups[2].Value;
        var parts = asset.AbsolutePath.Split('/');
        if (asset.Scheme != "https" || asset.Host != "github.com" || !asset.IsDefaultPort ||
            asset.UserInfo.Length != 0 || asset.Query.Length != 0 || asset.Fragment.Length != 0 ||
            parts.Length != 7 || parts[1] != owner || parts[2] != name ||
            parts[3] != "releases" || parts[4] != "download" || !TagPattern().IsMatch(parts[5]) ||
            parts[5].Contains("..", StringComparison.Ordinal))
            throw new InvalidDataException("插件发布来源或标签无效。");
        string repository = owner + "/" + name;
        return ["attestation", "verify", Path.GetFullPath(file), "--repo", repository,
            "--signer-workflow", repository + "/.github/workflows/release.yml",
            "--source-ref", "refs/tags/" + parts[5], "--deny-self-hosted-runners"];
    }

    internal static string? FindGitHubCli(string programFiles, string? searchPath)
    {
        var directories = (searchPath ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(path => path.Trim().Trim('"'));
        if (Path.IsPathFullyQualified(programFiles))
            directories = directories.Prepend(Path.Combine(programFiles, "GitHub CLI"));
        foreach (string directory in directories)
        {
            // 仅搜索绝对路径，不让当前目录中的同名文件成为验证工具。
            if (!Path.IsPathFullyQualified(directory)) continue;
            try
            {
                string executable = Path.Combine(Path.GetFullPath(directory), "gh.exe");
                if (File.Exists(executable)) return executable;
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { }
        }
        return null;
    }

    internal static async Task VerifyAsync(string file, MarketEntry entry, CancellationToken token)
    {
        string? gh = FindGitHubCli(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetEnvironmentVariable("PATH"));
        if (gh is null)
            throw new InvalidOperationException("需要安装 GitHub CLI（gh）才能验证插件发布证明。");
        var start = new ProcessStartInfo(gh)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string arg in VerificationArguments(file, entry)) start.ArgumentList.Add(arg);
        start.Environment["GH_PROMPT_DISABLED"] = "1";
        start.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";
        using var process = Process.Start(start) ?? throw new IOException("无法启动 GitHub CLI。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        // 同时排空输出，避免子进程因管道写满而阻塞。错误输出可能包含本机信息。
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
            await Task.WhenAll(output, error);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("插件发布证明验证超时。");
        }
        if (process.ExitCode != 0)
            throw new InvalidDataException("插件发布证明验证失败。请检查网络、GitHub CLI 登录状态及发布工作流。");
    }
}
