using System.Diagnostics;
using Shortpad.Platform.Text;

namespace Shortpad.Platform.Unix;

public sealed class UnixTextClipboard : ITextClipboard
{
    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        var start = UnixClipboardPlan.Create(OperatingSystem.IsMacOS(), Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"),
            Environment.GetEnvironmentVariable("DISPLAY"), FindExecutable);
        WriteToProcess(start, text, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
    }

    internal static async Task WriteToProcess(ProcessStartInfo start, string text, TimeSpan timeout)
    {
        using var deadline = new CancellationTokenSource(timeout);
        using var process = Process.Start(start) ?? throw new IOException("无法启动剪贴板工具。");
        try
        {
            await process.StandardInput.WriteAsync(text.AsMemory(), deadline.Token).ConfigureAwait(false);
            await process.StandardInput.FlushAsync(deadline.Token).ConfigureAwait(false);
            process.StandardInput.Close();
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            if (process.ExitCode != 0) throw new IOException("剪贴板工具执行失败。");
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
            throw new TimeoutException("写入剪贴板超时。");
        }
        catch
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
            throw;
        }
    }

    private static string? FindExecutable(string name)
    {
        if (OperatingSystem.IsWindows()) return null;
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (!Path.IsPathFullyQualified(directory)) continue;
            string path = Path.Combine(directory, name);
            if (!File.Exists(path)) continue;
            var mode = File.GetUnixFileMode(path);
            if ((mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0) return path;
        }
        return null;
    }
}
