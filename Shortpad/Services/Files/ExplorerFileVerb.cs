using Shortpad.Platform.Files;
using Shortpad.Managers.Platform;
using System.IO;

namespace Shortpad.Services.Files;

internal static class ExplorerFileVerb
{
    private const string Owner = "Shortpad.FileImport.v1";

    internal static string Command(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.IndexOfAny(['"', '\0', '\r', '\n']) >= 0)
            throw new ArgumentException("程序路径无效。");
        return "\"" + executable + "\" --add-file \"%1\"";
    }

    internal static (bool? Enabled, string Message) Inspect(string executable, IExplorerVerbStore? store = null)
    {
        try
        {
            store ??= ExplorerVerbStores.Create();
            string? owner = store.ReadOwner();
            if (owner == null) return (false, "Windows 11 中可在“显示更多选项”找到此菜单。");
            if (owner != Owner) return (null, "发现同名注册项，无法管理。");
            if (store.ReadCommand() != Command(executable))
                return (null, "菜单路径已失效，可勾选以修复。");
            return (true, "Windows 11 中可在“显示更多选项”找到此菜单。");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or
            System.IO.IOException or ArgumentException or InvalidOperationException)
        {
            return (null, "无法读取菜单状态，请检查程序路径和当前用户权限。");
        }
    }

    // 仅在用户显式操作设置页后才访问注册表。
    internal static string SetEnabled(bool enabled, string executable, IExplorerVerbStore? store = null)
    {
        store ??= ExplorerVerbStores.Create();
        string? existing = store.ReadOwner();
        if (existing != null && existing != Owner) return "发现同名注册项，未修改。";
        if (!enabled)
        {
            if (existing != null) store.Delete();
            return "已移除 Shortpad 右键菜单。";
        }
        string command = Command(executable);
        store.Write(command, executable, Owner);
        return "已启用。Windows 11 可在“显示更多选项”中找到。";
    }
}
