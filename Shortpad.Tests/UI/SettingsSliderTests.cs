using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class SettingsSliderTests
{
    [Theory]
    [InlineData("LightTheme.xaml")]
    [InlineData("DarkTheme.xaml")]
    public void SettingsSlider_LayoutsAndRespondsToCommands(string theme)
    {
        WpfTestHost.Run(() =>
        {
            var resources = Application.Current.Resources;
            var dictionary = (ResourceDictionary)Application.LoadComponent(
                new Uri($"/Shortpad.UI;component/Themes/{theme}", UriKind.Relative));
            resources.MergedDictionaries.Add(dictionary);
            try
            {
                var styles = (ResourceDictionary)Application.LoadComponent(
                    new Uri("/Shortpad.UI;component/Styles/Slider/SliderStyle.xaml", UriKind.Relative));
                var slider = new Slider
                {
                    Style = (Style)styles["SettingsSlider"],
                    Minimum = 0, Maximum = 10, Value = 5, Width = 120
                };
                slider.ApplyTemplate();
                slider.Measure(new Size(120, 24));
                slider.Arrange(new Rect(0, 0, 120, 24));
                slider.UpdateLayout();
                var track = Assert.IsType<Track>(slider.Template.FindName("PART_Track", slider));
                Assert.True(track.ActualWidth > 0);
                Assert.True(track.Thumb.ActualWidth > 0);
                Slider.IncreaseLarge.Execute(null, slider);
                Assert.True(slider.Value > 5);
                Assert.IsType<SolidColorBrush>(dictionary["BlacklistFrameBrush"]);
                Assert.IsType<SolidColorBrush>(dictionary["SliderThumbBorderBrush"]);
            }
            finally
            {
                resources.MergedDictionaries.Remove(dictionary);
            }
        });
    }
}
