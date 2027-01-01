using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Shortpad.Platform.Interaction;

namespace Shortpad.Platform.Unix;

/// <summary>仅支持本机 X11 的 EWMH 窗口管理器；Wayland 需要单独的桌面协议适配。</summary>
public sealed class UnixX11WindowSearch : IOpenWindowSearch
{
    private static readonly Regex Row = new(@"^(0x[0-9a-fA-F]+)\s+(-?\d+)\s+(\d+)\s+(\S+)\s+(.+)$",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private readonly Func<CancellationToken, string?> list;
    private readonly Func<nint, bool> activate;
    private readonly Func<uint, (string Name, long Start)?> identify;
    private readonly string host;

    internal UnixX11WindowSearch(Func<CancellationToken, string?> list, Func<nint, bool> activate,
        Func<uint, (string Name, long Start)?> identify, string host)
    {
        this.list = list;
        this.activate = activate;
        this.identify = identify;
        this.host = host;
    }

    public static UnixX11WindowSearch? TryCreate()
    {
        if (!OperatingSystem.IsLinux() ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
            string.Equals(Environment.GetEnvironmentVariable("XDG_SESSION_TYPE"), "wayland", StringComparison.OrdinalIgnoreCase) ||
            !Regex.IsMatch(Environment.GetEnvironmentVariable("DISPLAY") ?? "", @"^(?:unix)?:\d+(?:\.\d+)?$"))
            return null;
        const string tool = "/usr/bin/wmctrl";
        if (!File.Exists(tool)) return null;
        return new(token => Run(tool, ["-l", "-p"], token),
            handle => Run(tool, ["-i", "-a", $"0x{(nuint)handle:x}"], CancellationToken.None) is not null,
            Identify, Environment.MachineName);
    }

    public OpenWindowTarget? Read(nint handle) => handle == 0 ? null :
        Snapshot(CancellationToken.None).FirstOrDefault(w => w.Handle == handle);

    public IReadOnlyList<OpenWindowTarget> Snapshot(CancellationToken token)
    {
        if (token.IsCancellationRequested || list(token) is not { } output) return [];
        var result = new List<OpenWindowTarget>();
        var seen = new HashSet<nint>();
        foreach (string line in output.Split('\n'))
        {
            if (token.IsCancellationRequested) return [];
            if (!TryParse(line.TrimEnd('\r'), host, out var handle, out uint pid, out string title) ||
                pid == Environment.ProcessId || !seen.Add(handle)) continue;
            if (identify(pid) is not { } process) continue;
            result.Add(new(handle, pid, title, process.Name) { ProcessStartUtcTicks = process.Start });
        }
        return token.IsCancellationRequested ? [] : result;
    }

    public bool Activate(OpenWindowTarget target)
    {
        // 重新读取窗口和进程启动时间，拒绝已关闭或复用的句柄。
        return target.ProcessStartUtcTicks.HasValue && Read(target.Handle) == target && activate(target.Handle);
    }

    internal static bool TryParse(string line, string host, out nint handle, out uint pid, out string title)
    {
        handle = 0; pid = 0; title = "";
        var match = Row.Match(line);
        if (!match.Success || !string.Equals(match.Groups[4].Value, host, StringComparison.OrdinalIgnoreCase) ||
            !uint.TryParse(match.Groups[1].Value.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint id) ||
            id == 0 || !uint.TryParse(match.Groups[3].Value, out pid) || pid == 0 ||
            string.IsNullOrWhiteSpace(match.Groups[5].Value)) return false;
        handle = (nint)(nuint)id;
        title = match.Groups[5].Value;
        return true;
    }

    private static (string Name, long Start)? Identify(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById(checked((int)pid));
            return (process.ProcessName, process.StartTime.ToUniversalTime().Ticks);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or
            System.ComponentModel.Win32Exception or OverflowException) { return null; }
    }

    internal static string? Run(string executable, string[] arguments, CancellationToken token)
    {
        try { return RunAsync(executable, arguments, token).GetAwaiter().GetResult(); }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or
            System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
    }

    private static async Task<string?> RunAsync(string executable, string[] arguments, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8, CreateNoWindow = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("无法启动窗口查询工具。");
        try
        {
            var output = new StringBuilder();
            char[] buffer = new char[4096];
            int count;
            while ((count = await process.StandardOutput.ReadAsync(buffer.AsMemory(), deadline.Token).ConfigureAwait(false)) != 0)
            {
                if (output.Length + count > 1_048_576) throw new IOException("窗口列表过长。");
                output.Append(buffer, 0, count);
            }
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            return process.ExitCode == 0 ? output.ToString() : null;
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
        }
    }
}
