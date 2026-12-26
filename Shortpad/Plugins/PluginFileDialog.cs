using Microsoft.Win32;
using Shortpad.Helpers.Platform;
using System.IO;
using System.Windows;

namespace Shortpad.Plugins;

internal static class PluginFileDialog
{
    internal static string? Select(Window? owner)
    {
        Directory.CreateDirectory(AppPathHelper.PluginFolder);
        var dialog = new OpenFileDialog
        {
            Filter = "插件模块 (*.dll)|*.dll",
            InitialDirectory = AppPathHelper.PluginFolder,
            Title = "选择插件模块 DLL",
            CheckFileExists = true
        };
        return (owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true ? dialog.FileName : null;
    }
}
