using System.Windows;
using System.Windows.Controls;
using Shortpad.UI.Media;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class IconPickerTests
{
    [Fact]
    public void BuiltInCatalogPathsResolveToSharedVectorImages()
    {
        WpfTestHost.Run(() =>
        {
            var items = BuiltInIconCatalog.Items;
            Assert.Equal(items.Count, items.Select(item => item.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(items, item =>
            {
                Assert.True(LegacyIconMap.TryResolve(item.Path, out var image));
                Assert.Same(item.Image, image);
            });
        });
    }

    [Fact]
    public void BuiltInSearchAndSelectionReturnVectorIdentity()
    {
        WpfTestHost.Run(() =>
        {
            var window = new SelectImageWindow();
            try
            {
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                var search = Assert.IsType<TextBox>(window.FindName("SearchBox"));
                search.Text = "文本片段";
                var item = Assert.Single(window.ImageItems);
                Assert.True(item.IsVector);
                Assert.True(LegacyIconMap.TryResolve(item.Path, out _));
                var list = Assert.IsType<ListView>(window.FindName("ImageListView"));
                list.SelectedItem = item;
                string? chosen = null;
                window.ImageConfirmed += (_, path) => chosen = path;
                Assert.IsType<Button>(window.FindName("ConfirmButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(item.Path, chosen);
            }
            finally { if (window.IsLoaded) window.Close(); }
        });
    }

    [Fact]
    public void SystemCategoryHasSelectableIconsAndSearchCanClearResults()
    {
        WpfTestHost.Run(() =>
        {
            var window = new SelectImageWindow();
            try
            {
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.IsType<ComboBox>(window.FindName("CategoryBox")).SelectedIndex = 2;
                Assert.NotEmpty(window.ImageItems);
                Assert.All(window.ImageItems, item => Assert.False(item.IsVector));
                Assert.IsType<TextBox>(window.FindName("SearchBox")).Text = "no-such-icon";
                Assert.Empty(window.ImageItems);
            }
            finally { window.Close(); }
        });
    }
}
