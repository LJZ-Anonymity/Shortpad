using System.Windows;
using System.Windows.Controls;
using Shortpad.Models;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class FindAppsWindowTests
{
    [Fact]
    public void SaveRequiresCurrentSelection()
    {
        WpfTestHost.Run(() =>
        {
            var window = new FindAppsWindow();
            try
            {
                var list = (ListView)window.FindName("ApplicationsListView");
                var save = (Button)window.FindName("SaveButton");
                list.ItemsSource = null;
                var app = new AppInfo { Name = "测试应用", Location = "fake.exe" };
                list.Items.Add(app);
                Assert.False(save.IsEnabled);
                list.SelectedItem = app;
                Assert.True(save.IsEnabled);
                list.SelectedItem = null;
                Assert.False(save.IsEnabled);
                bool selected = false;
                window.ApplicationSelected += (_, _) => selected = true;
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(selected);
            }
            finally { window.Close(); }
        });
    }
}
