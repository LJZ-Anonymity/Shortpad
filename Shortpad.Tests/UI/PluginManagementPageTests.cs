using System.IO;
using System.Windows;
using System.Windows.Controls;
using Shortpad.Helpers.Platform;
using Shortpad.Managers;
using Shortpad.Views.Settings.Integration.Plugins;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class PluginManagementPageTests
{
    [Fact]
    public void ListsLocalFilesWithoutStartingPlugins()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        string root = AppPathHelper.PluginFolder;
        string file = Path.Combine(root, "layout-test-" + Guid.NewGuid().ToString("N") + ".dll");
        Directory.CreateDirectory(root);
        File.WriteAllBytes(file, [0]); // 仅用于验证列表；页面不得加载它。
        try
        {
            WpfTestHost.Run(() =>
            {
                var page = new PluginManagementControl();
                var window = new Window { Content = page, Width = 700, Height = 500, Opacity = 0,
                    ShowActivated = false, ShowInTaskbar = false };
                window.Show();
                try
                {
                    window.UpdateLayout();
                    var list = (ListBox)page.FindName("PluginList");
                    Assert.Contains(list.Items.Cast<object>(), item =>
                        string.Equals(item.GetType().GetProperty("Path")?.GetValue(item) as string,
                            file, StringComparison.OrdinalIgnoreCase));
                    Assert.DoesNotContain(ActionManager.SharedModuleLoader.GetAllCachedMetadata(),
                        item => string.Equals(item.ModulePath, file, StringComparison.OrdinalIgnoreCase));
                }
                finally { window.Close(); }
            });
        }
        finally { File.Delete(file); }
    }
}
