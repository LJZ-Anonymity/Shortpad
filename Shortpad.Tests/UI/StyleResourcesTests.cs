using Shortpad.UI.Converters;
using Shortpad.Tests;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests.UI;

/// <summary>
/// 样式资源与转换器的可用性检查。
/// UIKIT-01 要求合并重复样式时"无新增绑定错误"，
/// 这里实际加载主题字典并解析资源键，能捕获 XAML 层面的失效。
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class StyleResourcesTests
{
    private readonly ITestOutputHelper _output;

    public StyleResourcesTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// 按 pack URI 加载主题字典。
    /// WPF 会把 XAML 编译成 BAML 打包进 *.g.resources，
    /// 因此既不能读源文件，也不能把 BAML 流交给 XamlReader（它只接受 XML 文本）。
    /// </summary>
    private static ResourceDictionary LoadTheme(string fileName)
        => (ResourceDictionary)Application.LoadComponent(
               new Uri($"/Shortpad.UI;component/Themes/{fileName}", UriKind.Relative));

    [Theory]
    [InlineData("DarkTheme.xaml")]
    [InlineData("LightTheme.xaml")]
    public void ThemeDictionary_LoadsAndExposesExpectedKeys(string fileName)
    {
        var dict = LoadTheme(fileName);

        // 两套主题都要提供这些键，否则切换主题时会出现未解析引用
        foreach (string key in new[] { "WindowBackgroundBrush", "TextBrush", "AccentColor" })
        {
            Assert.True(dict.Contains(key), $"{fileName} 缺少资源键 {key}");
        }
    }

    [Theory]
    [InlineData("LightTheme.xaml")]
    [InlineData("DarkTheme.xaml")]
    public void InteractiveColors_HaveReadableContrast(string fileName)
    {
        var theme = LoadTheme(fileName);
        double Luminance(string key)
        {
            var color = key == "White" ? Colors.White : Assert.IsType<SolidColorBrush>(theme[key]).Color;
            static double Linear(byte channel)
            {
                double value = channel / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }
        void Check(string foreground, string background, double minimum)
        {
            double a = Luminance(foreground), b = Luminance(background);
            double ratio = (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
            Assert.True(ratio >= minimum, $"{fileName}: {foreground}/{background} = {ratio:F2}:1");
        }

        Check("TextBrush", "ButtonBrush", 4.5);
        Check("White", "BlueButtonBrush", 4.5);
        Check("White", "BlueButtonHoverBrush", 4.5);
        Check("White", "BlueButtonPressedBrush", 4.5);
        Check("TextSecondaryBrush", "PopupSurfaceBrush", 4.5);
        Check("SettingsButtonBorderBrush", "SettingsButtonBrush", 3);
        Check("TextBoxBorderBrush", "TextBoxBackgroundBrush", 3);
        Check("ComboBoxBorderBrush", "ComboBoxBackgroundBrush", 3);
        Check("CheckBoxBorderBrush", "CheckBoxBackgroundBrush", 3);
        Check("ControlFocusBrush", "PopupSurfaceBrush", 3);
        Check("SliderTrackBrush", "PopupSurfaceBrush", 3);
    }

    [Fact]
    public void MergedConverters_PreserveDistinctDefaults()
    {
        // 合并为共享基类后，两者仍需保持各自的默认数量，否则既有布局会变
        var width = new GridWidthConverter();
        var height = new GridHeightConverter();

        var args = new object[] { 40.0, 2.0 };
        Assert.Equal(166.0, width.Convert(args, typeof(double), null!, null!));
        Assert.Equal(124.0, height.Convert(args, typeof(double), null!, null!));
    }

    [Fact]
    public void ImplicitTextBoxStyle_UsesThemeCaretAndSelectionBrushes()
    {
        var styles = (ResourceDictionary)Application.LoadComponent(
            new Uri("/Shortpad.UI;component/Styles/Common/BaseStyles.xaml", UriKind.Relative));
        var style = Assert.IsType<Style>(styles[typeof(TextBox)]);

        var caretSetter = style.Setters.OfType<Setter>()
            .Single(setter => setter.Property == TextBox.CaretBrushProperty);
        var selectionSetter = style.Setters.OfType<Setter>()
            .Single(setter => setter.Property == TextBox.SelectionBrushProperty);

        Assert.Equal("TextBoxCaretBrush", Assert.IsType<DynamicResourceExtension>(caretSetter.Value).ResourceKey);
        Assert.Equal("TextBoxSelectionBrush", Assert.IsType<DynamicResourceExtension>(selectionSetter.Value).ResourceKey);
    }
}
