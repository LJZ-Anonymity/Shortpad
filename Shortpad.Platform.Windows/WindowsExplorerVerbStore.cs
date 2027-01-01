using Microsoft.Win32;
using Shortpad.Platform.Files;

namespace Shortpad.Platform.Windows;

public sealed class WindowsExplorerVerbStore : IExplorerVerbStore
{
    private const string KeyPath = @"Software\Classes\*\shell\Shortpad.AddFile";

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
