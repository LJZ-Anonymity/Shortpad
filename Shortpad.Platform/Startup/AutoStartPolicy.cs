using System.Security;
using System.Text.RegularExpressions;

namespace Shortpad.Platform.Startup;

public enum AutoStartRegistrationKind { Missing, Current, Stale, Conflict, Unreadable }
public sealed record AutoStartRegistration(AutoStartRegistrationKind Kind, bool? Disabled, string? Message = null);

public static class AutoStartPolicy
{
    public static AutoStartRegistration Inspect(IAutoStartStore store, string executable,
        Func<string, bool> isOwnedExecutable, StringComparison comparison, Func<string, bool>? exists = null)
    {
        try
        {
            return InspectSnapshot(store.Read(), executable, isOwnedExecutable, comparison, exists);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
        {
            return new(AutoStartRegistrationKind.Unreadable, null, "无法读取自启动状态，请检查权限。");
        }
    }

    private static AutoStartRegistration InspectSnapshot((string? Command, bool? Disabled) snapshot, string executable,
        Func<string, bool> isOwnedExecutable, StringComparison comparison, Func<string, bool>? exists)
    {
        var (command, disabled) = snapshot;
        if (command is null) return new(AutoStartRegistrationKind.Missing, disabled);
        var match = Regex.Match(command.Trim(), """^(?:"([^"]+)"|(\S+))\s+-autorun$""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        string path = match.Success ? (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value) : "";
        if (!Path.IsPathFullyQualified(path) || !isOwnedExecutable(path))
            return new(AutoStartRegistrationKind.Conflict, disabled, "同名启动项格式或目标不匹配，未修改。");
        bool current = string.Equals(Path.GetFullPath(path), Path.GetFullPath(executable), comparison) &&
            (exists ?? File.Exists)(path);
        return new(current ? AutoStartRegistrationKind.Current : AutoStartRegistrationKind.Stale, disabled);
    }

    public static Action Apply(IAutoStartStore store, bool enabled, string executable,
        Func<string, bool> isOwnedExecutable, StringComparison comparison, Func<string, string> buildCommand,
        string disabledMessage, Func<string, bool>? exists = null)
    {
        var snapshot = store.Read();
        var status = InspectSnapshot(snapshot, executable, isOwnedExecutable, comparison, exists);
        if (status.Kind is AutoStartRegistrationKind.Conflict or AutoStartRegistrationKind.Unreadable)
            throw new InvalidOperationException(status.Message);
        if (enabled && status.Disabled == true) throw new InvalidOperationException(disabledMessage);
        if (enabled && !(exists ?? File.Exists)(executable)) throw new InvalidOperationException("当前程序文件不存在。");
        string? previous = snapshot.Command;
        string? next = enabled ? buildCommand(executable) : null;
        if (store.Read() != snapshot) throw new IOException("启动项已改变，请重试。");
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
        return () =>
        {
            if (store.Read().Command != next) throw new IOException("启动项已被其他程序修改，未覆盖。");
            store.Write(previous);
        };
    }
}
