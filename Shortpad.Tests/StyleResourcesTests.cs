using Shortpad.UI.Converters;
using System.Windows;
using System.Windows.Controls;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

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
            new Uri("/Shortpad.UI;component/Styles/BaseStyles.xaml", UriKind.Relative));
        var style = Assert.IsType<Style>(styles[typeof(TextBox)]);

        var caretSetter = style.Setters.OfType<Setter>()
            .Single(setter => setter.Property == TextBox.CaretBrushProperty);
        var selectionSetter = style.Setters.OfType<Setter>()
            .Single(setter => setter.Property == TextBox.SelectionBrushProperty);

        Assert.Equal("TextBoxCaretBrush", Assert.IsType<DynamicResourceExtension>(caretSetter.Value).ResourceKey);
        Assert.Equal("TextBoxSelectionBrush", Assert.IsType<DynamicResourceExtension>(selectionSetter.Value).ResourceKey);
    }
}
