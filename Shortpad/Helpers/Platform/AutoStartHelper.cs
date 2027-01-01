using Shortpad.Platform.Startup;
using Shortpad.Platform.Windows;
using System.IO;

namespace Shortpad.Helpers.Platform;

internal enum AutoStartKind { Missing, Current, Stale, Conflict, Unreadable }
internal sealed record AutoStartStatus(AutoStartKind Kind, bool? WindowsDisabled, string? Message = null);
public static class AutoStartHelper
{
    internal static string GetExecutablePath() => Environment.ProcessPath ?? "";

    private static bool IsShortpadExecutable(string path) =>
        string.Equals(Path.GetFileName(path), "Shortpad.exe", StringComparison.OrdinalIgnoreCase);

    internal static string BuildStartupCommand(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.IndexOfAny(['"', '\0', '\r', '\n']) >= 0 ||
            !string.Equals(Path.GetFileName(executable), "Shortpad.exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("无法确定 Shortpad 可执行文件路径。");
        return AutoStartCommand.Format(Path.GetFullPath(executable));
    }

    internal static AutoStartStatus Inspect(string executable, IAutoStartStore? store = null, Func<string, bool>? exists = null)
    {
        var result = AutoStartPolicy.Inspect(store ?? new WindowsAutoStartStore(), executable,
            IsShortpadExecutable, StringComparison.OrdinalIgnoreCase, exists);
        var kind = result.Kind switch
        {
            AutoStartRegistrationKind.Missing => AutoStartKind.Missing,
            AutoStartRegistrationKind.Current => AutoStartKind.Current,
            AutoStartRegistrationKind.Stale => AutoStartKind.Stale,
            AutoStartRegistrationKind.Conflict => AutoStartKind.Conflict,
            _ => AutoStartKind.Unreadable
        };
        return new(kind, result.Disabled, result.Message);
    }

    // 若随后保存设置失败，向调用方返回回滚操作。
    internal static bool TrySet(bool enabled, string executable, out string? error, out Action? rollback,
        IAutoStartStore? store = null, Func<string, bool>? exists = null)
    {
        store ??= new WindowsAutoStartStore();
        error = null;
        rollback = null;
        try
        {
            rollback = AutoStartPolicy.Apply(store, enabled, executable, IsShortpadExecutable,
                StringComparison.OrdinalIgnoreCase, BuildStartupCommand,
                "Windows 已禁用此启动项，请在 Windows 设置的启动应用中启用。", exists);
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
