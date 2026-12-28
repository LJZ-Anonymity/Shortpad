using System.Windows;
using System.Windows.Controls;
using Shortpad.Models;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests;

[Collection(WpfCollection.Name)]
public sealed class FindAppsScrollBarTests
{
    [Fact]
    public void ApplicationListUsesVerticalVirtualizationWithoutHorizontalScrolling()
    {
        WpfTestHost.Run(() =>
        {
            var window = new FindAppsWindow();
            try
            {
                var list = Assert.IsType<ListView>(window.FindName("ApplicationsListView"));
                Assert.Equal(ScrollBarVisibility.Disabled, ScrollViewer.GetHorizontalScrollBarVisibility(list));
                Assert.Equal(ScrollBarVisibility.Auto, ScrollViewer.GetVerticalScrollBarVisibility(list));
                Assert.True(ScrollViewer.GetCanContentScroll(list));
                Assert.True(VirtualizingPanel.GetIsVirtualizing(list));
                Assert.Equal(VirtualizationMode.Recycling, VirtualizingPanel.GetVirtualizationMode(list));
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData("studio", true)]
    [InlineData("tools", true)]
    [InlineData("missing", false)]
    [InlineData("", true)]
    public void MatchesNameOrPath(string query, bool expected) =>
        Assert.Equal(expected, FindAppsWindow.Matches(new AppInfo { Name = "VoiceStudio", Location = @"E:\Tools\VoiceStudio.exe" }, query));
}
