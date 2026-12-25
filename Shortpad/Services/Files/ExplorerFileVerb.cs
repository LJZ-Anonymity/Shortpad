using Microsoft.Win32;
using System.IO;

namespace Shortpad.Services.Files;

internal interface IExplorerVerbStore
{
    string? ReadOwner();
    string? ReadCommand();
    void Write(string command, string executable, string owner);
    void Delete();
}

internal static class ExplorerFileVerb
{
    private const string KeyPath = @"Software\Classes\*\shell\Shortpad.AddFile";
    private const string Owner = "Shortpad.FileImport.v1";

    internal static string Command(string executable)
    {
        if (!Path.IsPathFullyQualified(executable) || executable.IndexOfAny(['"', '\0', '\r', '\n']) >= 0)
            throw new ArgumentException("程序路径无效。");
        return "\"" + executable + "\" --add-file \"%1\"";
    }

    private sealed class RegistryStore : IExplorerVerbStore
    {
        public string? ReadOwner()
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key == null ? null : key.GetValue("ShortpadManaged") as string ?? "";
        }

        public string? ReadCommand()
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath + @"\command");
            return key?.GetValue("") as string;
        }

        public void Write(string command, string executable, string owner)
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true)!;
            key.SetValue("ShortpadManaged", owner);
            key.SetValue("MUIVerb", "添加到 Shortpad");
            key.SetValue("Icon", "\"" + executable + "\"");
            key.SetValue("MultiSelectModel", "Single");
            using var cmd = key.CreateSubKey("command", writable: true)!;
            cmd.SetValue("", command, RegistryValueKind.String);
        }

        public void Delete() => Registry.CurrentUser.DeleteSubKeyTree(KeyPath, false);
    }

    internal static (bool? Enabled, string Message) Inspect(string executable, IExplorerVerbStore? store = null)
    {
        try
        {
            store ??= new RegistryStore();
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

    // The registry is touched only after an explicit settings-page action.
    internal static string SetEnabled(bool enabled, string executable, IExplorerVerbStore? store = null)
    {
        store ??= new RegistryStore();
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
