using System.Windows;
using System.Windows.Controls;
using Shortpad.Database.Core;
using Shortpad.Helpers.Platform;
using Shortpad.Services.Files;
using Shortpad.Windows.FloatingWindows;
using Shortpad.Windows.Menus;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class FloatingActionMenuTests
{
    [Fact]
    public void DeleteIsRemovedOnlyForSingleFloatingAction()
    {
        Assert.StartsWith(System.IO.Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        using var db = new ButtonDatabase();
        string table = "floating_menu_test_" + Guid.NewGuid().ToString("N");
        db.CreateButtonTable(table);
        try
        {
            db.TryInsertFileAction(FileActionFactory.Create(@"C:\test\sample.txt", 11, ""), table);
            WpfTestHost.Run(() =>
            {
                var floating = new FloatingActionWindow(11, table);
                var menu = new OperationMenu(11, table, floating, () => false);
                var other = new OperationMenu(11, table, null, () => false);
                try
                {
                    var panel = (StackPanel)menu.FindName("MainStackPanel");
                    var delete = (Button)menu.FindName("DeleteAction");
                    Assert.DoesNotContain(delete, panel.Children.Cast<UIElement>());
                    var otherPanel = (StackPanel)other.FindName("MainStackPanel");
                    Assert.Contains((Button)other.FindName("DeleteAction"), otherPanel.Children.Cast<UIElement>());
                    Assert.Contains((Button)menu.FindName("CutAction"), panel.Children.Cast<UIElement>());
                }
                finally { menu.Close(); other.Close(); floating.Close(); }
            });
        }
        finally { db.DeleteButtonTable(table); }
    }
}
