using Microsoft.Win32;
using System.IO;
using System.Text.RegularExpressions;

namespace Shortpad.Helpers.Platform;

internal enum AutoStartKind { Missing, Current, Stale, Conflict, Unreadable }
internal sealed record AutoStartStatus(AutoStartKind Kind, bool? WindowsDisabled, string? Message = null);
internal interface IAutoStartStore
{
    (string? Command, bool? WindowsDisabled) Read();
    void Write(string? command);
}

public static class AutoStartHelper
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovalPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "Shortpad";

    internal static string GetExecutablePath() => Environment.ProcessPath ?? "";

    private sealed class RegistryStore : IAutoStartStore
    {
        public (string?, bool?) Read()
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunPath);
            object? value = run?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            if (value != null && value is not string) throw new IOException("启动项格式无法识别。");
            using var approval = Registry.CurrentUser.OpenSubKey(ApprovalPath);
            object? state = approval?.GetValue(ValueName);
            bool? disabled = state is byte[] { Length: > 0 } bytes ? bytes[0] switch
            {
                2 or 6 => false,
                3 or 7 => true,
                _ => null
            } : null;
            return ((string?)value, disabled);
        }

        public void Write(string? command)
        {
#if DEBUG
            throw new InvalidOperationException("调试版本不写入系统自启动项，请使用正式安装版本。");
#else
            using var key = Registry.CurrentUser.CreateSubKey(RunPath, writable: true)
                ?? throw new IOException("无法打开当前用户启动项。");
            if (command == null) key.DeleteValue(ValueName, false);
            else key.SetValue(ValueName, command, RegistryValueKind.String);
#endif
        }
    }

    internal static string BuildStartupCommand(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.IndexOfAny(['"', '\0', '\r', '\n']) >= 0 ||
            !string.Equals(Path.GetFileName(executable), "Shortpad.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("无法确定 Shortpad 可执行文件路径。");
        return $"\"{Path.GetFullPath(executable)}\" -autorun";
    }

    internal static AutoStartStatus Inspect(string executable, IAutoStartStore? store = null, Func<string, bool>? exists = null)
    {
        try
        {
            var (command, disabled) = (store ?? new RegistryStore()).Read();
            if (command == null) return new(AutoStartKind.Missing, disabled);
            var match = Regex.Match(command.Trim(), """^(?:"([^"]+)"|(\S+))\s+-autorun$""",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            string path = match.Success ? (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value) : "";
            if (!Path.IsPathFullyQualified(path) ||
                !string.Equals(Path.GetFileName(path), "Shortpad.exe", StringComparison.OrdinalIgnoreCase))
                return new(AutoStartKind.Conflict, disabled, "同名启动项格式或目标不匹配，未修改。");
            bool current = string.Equals(Path.GetFullPath(path), Path.GetFullPath(executable), StringComparison.OrdinalIgnoreCase)
                && (exists ?? File.Exists)(path);
            return new(current ? AutoStartKind.Current : AutoStartKind.Stale, disabled);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or ArgumentException or NotSupportedException)
        {
            return new(AutoStartKind.Unreadable, null, "无法读取自启动状态，请检查权限。");
        }
    }

    // Returns a rollback for the caller if saving the settings subsequently fails.
    internal static bool TrySet(bool enabled, string executable, out string? error, out Action? rollback,
        IAutoStartStore? store = null, Func<string, bool>? exists = null)
    {
        store ??= new RegistryStore();
        error = null;
        rollback = null;
        try
        {
            var status = Inspect(executable, store, exists);
            if (status.Kind is AutoStartKind.Conflict or AutoStartKind.Unreadable)
                throw new InvalidOperationException(status.Message);
            if (enabled && status.WindowsDisabled == true)
                throw new InvalidOperationException("Windows 已禁用此启动项，请在 Windows 设置的启动应用中启用。");
            if (enabled && !(exists ?? File.Exists)(executable))
                throw new InvalidOperationException("当前程序文件不存在。");
            string? previous = store.Read().Command;
            string? next = enabled ? BuildStartupCommand(executable) : null;
            store.Write(next);
            try
            {
                if (store.Read().Command != next) throw new IOException("启动项写入后复验失败。");
            }
            catch
            {
                store.Write(previous);
                throw;
            }
            rollback = () => store.Write(previous);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }
}
