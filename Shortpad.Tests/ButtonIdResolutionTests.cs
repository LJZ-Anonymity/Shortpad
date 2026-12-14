using Shortpad.Contracts.Models;
using Shortpad.Managers;
using Shortpad.Windows.MainWindows;
using System.Windows.Controls;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 按钮格位 ID 的解析。
/// 动作格位在 d04b680 改成模板绑定后，模板里的 Button 不再有 Name，
/// 而 ButtonManager 仍按控件名解析 ID，抛出的异常被 OpenMenu 静默吞掉，
/// 表现为右键动作按钮没有任何菜单弹出。这里锁定新的解析路径。
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class ButtonIdResolutionTests
{
    private readonly ITestOutputHelper _output;

    public ButtonIdResolutionTests(ITestOutputHelper output) => _output = output;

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

    [Fact]
    public void TemplatedButton_ResolvesIdFromSlotDataContext()
    {
        RunSta(() =>
        {
            int resolved = -1;
            var button = new Button
            {
                // 模板生成的按钮没有 Name，这正是回归点
                DataContext = new ActionSlotViewModel(buttonId: 37, row: 0, column: 0, data: null)
            };

            Assert.True(ButtonManager.TryGetButtonId(button, out resolved));
            _output.WriteLine($"解析结果={resolved}");
            Assert.Equal(37, resolved);
        });
    }

    [Fact]
    public void TemplatedButton_ResolvesIdEvenWhenSlotIsOccupied()
    {
        RunSta(() =>
        {
            // 有动作的格位 Tag 非空，但 Tag 里的 ButtonID 与格位 ID 是两回事，
            // 这里确保解析走的是格位数据而不是 Tag。
            var data = new ButtonData { ButtonID = 12, Title = "记事本" };
            var button = new Button
            {
                Tag = data,
                DataContext = new ActionSlotViewModel(buttonId: 5, row: 1, column: 2, data: data)
            };

            Assert.True(ButtonManager.TryGetButtonId(button, out int resolved));
            Assert.Equal(5, resolved);
        });
    }

    [Fact]
    public void NamedButton_StillResolvesForLegacyControls()
    {
        RunSta(() =>
        {
            // 设置窗口等位置仍手写 Name="Btn12" 的按钮，要保持兼容
            var button = new Button { Name = "Btn12" };

            Assert.True(ButtonManager.TryGetButtonId(button, out int resolved));
            Assert.Equal(12, resolved);
        });
    }

    [Fact]
    public void ButtonWithoutIdentity_ReportsFailure()
    {
        RunSta(() =>
        {
            var button = new Button();
            Assert.False(ButtonManager.TryGetButtonId(button, out int resolved));
            Assert.Equal(-1, resolved);
        });
    }
}
