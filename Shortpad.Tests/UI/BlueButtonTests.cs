using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class BlueButtonTests
{
    [Theory]
    [InlineData("LightTheme.xaml")]
    [InlineData("DarkTheme.xaml")]
    public void RenderedText_UsesButtonForeground_WithGlobalTextBlockStyle(string theme)
    {
        WpfTestHost.Run(() =>
        {
            var resources = Application.Current.Resources;
            var dictionary = (ResourceDictionary)Application.LoadComponent(
                new Uri($"/Shortpad.UI;component/Themes/{theme}", UriKind.Relative));
            resources.MergedDictionaries.Add(dictionary);
            try
            {
                foreach (bool enabled in new[] { true, false })
                {
                    var button = new Button
                    {
                        Style = (Style)Application.Current.FindResource("BlueButton"),
                        Content = "保存(S)",
                        IsEnabled = enabled,
                        Width = 90,
                        Height = 30
                    };
                    button.ApplyTemplate();
                    button.Measure(new Size(90, 30));
                    button.Arrange(new Rect(0, 0, 90, 30));
                    button.UpdateLayout();
                    var text = FindAccessText(button);
                    Assert.NotNull(text);
                    var expected = enabled ? Colors.White :
                        ((SolidColorBrush)dictionary["BlueButtonDisabledTextBrush"]).Color;
                    Assert.Equal(expected, ((SolidColorBrush)text!.Foreground).Color);
                }
            }
            finally
            {
                resources.MergedDictionaries.Remove(dictionary);
            }
        });
    }

    [Theory]
    [InlineData("LightTheme.xaml")]
    [InlineData("DarkTheme.xaml")]
    public void SelectImageWindow_ConfirmButtonUsesWhiteText(string theme)
    {
        WpfTestHost.Run(() =>
        {
            var resources = Application.Current.Resources;
            var dictionary = (ResourceDictionary)Application.LoadComponent(
                new Uri($"/Shortpad.UI;component/Themes/{theme}", UriKind.Relative));
            resources.MergedDictionaries.Add(dictionary);
            try
            {
                var window = new Shortpad.Windows.MainWindows.SelectImageWindow();
                try
                {
                    var button = Assert.IsType<Button>(window.FindName("ConfirmButton"));
                    button.IsEnabled = true;
                    button.ApplyTemplate();
                    button.Measure(new Size(73, 28));
                    button.Arrange(new Rect(0, 0, 73, 28));
                    button.UpdateLayout();
                    var text = FindAccessText(button);
                    Assert.NotNull(text);
                    Assert.Equal(Colors.White, ((SolidColorBrush)text!.Foreground).Color);
                    Assert.Equal("选择(S)", text.Text);
                    var grid = Assert.IsType<Grid>(window.Content);
                    var legacy = grid.Children.OfType<Button>().Single(b => Equals(b.Content, "取消"));
                    var expectedBackground = theme == "LightTheme.xaml" ? Colors.White : Color.FromRgb(0x1c, 0x1c, 0x1c);
                    Assert.Equal(expectedBackground, ((SolidColorBrush)legacy.Background).Color);
                }
                finally
                {
                    window.Close();
                }
            }
            finally
            {
                resources.MergedDictionaries.Remove(dictionary);
            }
        });
    }

    [Theory]
    [InlineData("LightTheme.xaml")]
    [InlineData("DarkTheme.xaml")]
    public void McpPrimaryButton_UsesWhiteText_WithMcpLocalTextBlockStyle(string theme)
    {
        WpfTestHost.Run(() =>
        {
            var resources = Application.Current.Resources;
            var dictionary = (ResourceDictionary)Application.LoadComponent(
                new Uri($"/Shortpad.UI;component/Themes/{theme}", UriKind.Relative));
            resources.MergedDictionaries.Add(dictionary);
            try
            {
                var control = new Shortpad.UserControls.SettingWindow.AuxiliaryFunctions.McpControl();
                var button = Assert.IsType<Button>(control.FindName("TestConnectionButton"));
                button.ApplyTemplate();
                button.Measure(new Size(120, 40));
                button.Arrange(new Rect(0, 0, 120, 40));
                button.UpdateLayout();
                var text = FindAccessText(button);
                Assert.NotNull(text);
                Assert.Equal(Colors.White, ((SolidColorBrush)text!.Foreground).Color);
                Assert.Equal("测试连接", text.Text);
            }
            finally
            {
                resources.MergedDictionaries.Remove(dictionary);
            }
        });
    }

    private static AccessText? FindAccessText(DependencyObject parent)
    {
        if (parent is AccessText text) return text;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var found = FindAccessText(VisualTreeHelper.GetChild(parent, i));
            if (found != null) return found;
        }
        return null;
    }
}
