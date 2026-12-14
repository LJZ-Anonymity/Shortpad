using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Controls;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 查找应用窗口的滚动条可见性验证。
/// 原先由 MouseEnter/MouseLeave 事件改写 Visibility，
/// 现改为 Style + DataTrigger 绑定 ListAreaGrid.IsMouseOver。
/// 这里实例化真实窗口，确认 XAML 能加载且初始状态符合预期。
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class FindAppsScrollBarTests
{
    private readonly ITestOutputHelper _output;

    public FindAppsScrollBarTests(ITestOutputHelper output) => _output = output;

    private static void RunSta(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (captured != null) throw new InvalidOperationException("STA 线程失败", captured);
    }

    /// <summary>
    /// 窗口的 XAML 引用 App.xaml 合并的全局资源（如 RoundedTextBox），
    /// 测试进程里没有 Application，需要先补上这些字典，否则资源查找失败。
    /// </summary>
    private static void EnsureApplicationResources()
    {
        if (Application.Current != null) return;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        // 与 App.xaml 的合并清单保持一致，缺一个都会让窗口 XAML 解析失败
        string[] dictionaries =
        {
            "BaseStyles.xaml",
            "CustomContextMenuStyle.xaml",
            "ComboBox/ComboBoxStyle.xaml",
            "ToggleButton/ToggleButton.xaml",
            "TextBlock/TextBlockStyles.xaml",
            "ScrollBar/ScrollBarStyle.xaml",
            "PasswordBox/PasswordBox.xaml",
            "ListView/ListViewStyles.xaml",
            "CheckBox/CheckBoxStyle.xaml",
            "GroupBox/GroupBoxStyle.xaml",
            "TextBox/TextBoxStyles.xaml",
            "ToolTip/TooltipStyle.xaml",
            "Canvas/CanvasStyles.xaml",
            "Button/ButtonStyles.xaml",
            "Slider/SliderStyle.xaml",
            "Image/ImageStyles.xaml"
        };

        foreach (string relative in dictionaries)
        {
            app.Resources.MergedDictionaries.Add(
                (ResourceDictionary)Application.LoadComponent(
                    new Uri($"/Shortpad.UI;component/Styles/{relative}", UriKind.Relative)));
        }

        app.Resources["GlobalFontFamily"] = new System.Windows.Media.FontFamily("微软雅黑");
    }

    [Fact]
    public void ScrollBars_StartCollapsed_AndAreBoundToHover()
    {
        Exception? failure = null;
        bool verticalCollapsed = false, horizontalCollapsed = false;
        bool bothHaveTrigger = false;

        RunSta(() =>
        {
            try
            {
                EnsureApplicationResources();
                var window = new Shortpad.Windows.MainWindows.FindAppsWindow();

                var vertical = window.FindName("VerticalScrollBar") as ScrollBar;
                var horizontal = window.FindName("HorizontalScrollBar") as ScrollBar;

                Assert.NotNull(vertical);
                Assert.NotNull(horizontal);

                verticalCollapsed = vertical!.Visibility == Visibility.Collapsed;
                horizontalCollapsed = horizontal!.Visibility == Visibility.Collapsed;

                // 两条滚动条都应通过样式触发器与鼠标状态关联，而不是由代码后置直接赋值
                bothHaveTrigger = vertical.Style?.Triggers.Count > 0
                                  && horizontal.Style?.Triggers.Count > 0;

                window.Close();
            }
            catch (Exception ex) { failure = ex; }
        });

        if (failure != null) throw new InvalidOperationException("窗口实例化失败", failure);

        _output.WriteLine($"vertical={verticalCollapsed} horizontal={horizontalCollapsed} trigger={bothHaveTrigger}");

        Assert.True(verticalCollapsed, "纵向滚动条初始应隐藏");
        Assert.True(horizontalCollapsed, "横向滚动条初始应隐藏");
        Assert.True(bothHaveTrigger, "滚动条应通过样式触发器控制可见性");
    }
}
