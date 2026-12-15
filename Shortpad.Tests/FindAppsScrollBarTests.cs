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

    [Fact]
    public void ScrollBars_StartCollapsed_AndAreBoundToHover()
    {
        bool verticalCollapsed = false, horizontalCollapsed = false;
        bool bothHaveTrigger = false;
        bool bothInheritImplicit = false;

        WpfTestHost.Run(() =>
        {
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

            // 内联样式若没有 BasedOn 隐式样式，会覆盖 Shortpad.UI 的自定义模板，
            // 回落到系统默认外观（带上下箭头的经典滚动条）。
            // 只读 Style.BasedOn（XAML 解析时已确定），不调用 ApplyTemplate。
            bothInheritImplicit = vertical.Style?.BasedOn != null
                                  && horizontal.Style?.BasedOn != null;

            window.Close();
        });

        _output.WriteLine($"vertical={verticalCollapsed} horizontal={horizontalCollapsed} trigger={bothHaveTrigger} basedOnImplicit={bothInheritImplicit}");

        Assert.True(verticalCollapsed, "纵向滚动条初始应隐藏");
        Assert.True(horizontalCollapsed, "横向滚动条初始应隐藏");
        Assert.True(bothHaveTrigger, "滚动条应通过样式触发器控制可见性");
        Assert.True(bothInheritImplicit, "内联样式应 BasedOn 隐式滚动条样式，否则会回落到系统默认模板");
    }
}
