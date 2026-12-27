using System.Windows;
using System.Windows.Controls;
using Shortpad.Windows.ToolWindows;
using Xunit;

namespace Shortpad.Tests.UI;

public sealed class UpdateUiTests
{
    [Fact]
    public void HistoryWindowLoadsBundledHistory()
    {
        WpfTestHost.Run(() =>
        {
            var window = new UpdateHistoryWindow();
            try
            {
                var list = Assert.IsType<ItemsControl>(window.FindName("HistoryList"));
                Assert.True(list.Items.Count > 0);
                Assert.Equal(Visibility.Collapsed, ((Button)window.FindName("ReleaseButton")).Visibility);
            }
            finally { window.Close(); }
        });
    }
}
