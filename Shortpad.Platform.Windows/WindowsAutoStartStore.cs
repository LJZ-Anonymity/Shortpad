using Microsoft.Win32;
using Shortpad.Platform.Startup;
using System.IO;

namespace Shortpad.Platform.Windows;

public sealed class WindowsAutoStartStore : IAutoStartStore
{
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovalPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = "Shortpad";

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
        using var key = Registry.CurrentUser.CreateSubKey(RunPath, writable: true)
            ?? throw new IOException("无法打开当前用户启动项。");
        if (command == null) key.DeleteValue(ValueName, false);
        else key.SetValue(ValueName, command, RegistryValueKind.String);
    }
}
