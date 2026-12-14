using Shortpad.Models;
using System.Windows;
using System.Windows.Controls;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 应用列表容器的复用与虚拟化验证。
/// FindAppsWindow 原先设了 CanContentScroll=False，
/// 会让 ItemsPanel 上的 IsVirtualizing 失效，窗口一打开就生成全部行。
/// </summary>
public sealed class AppListContainerTests
{
    private readonly ITestOutputHelper _output;

    public AppListContainerTests(ITestOutputHelper output) => _output = output;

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

    private static int RealizedCount(int itemCount, bool canContentScroll)
    {
        var items = Enumerable.Range(0, itemCount)
                              .Select(i => new AppInfo { Name = $"应用{i}", Location = $"C:\\app{i}.exe", Tag = "T" })
                              .ToList();

        var listView = new ListView
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel))),
            ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(TextBlock)) }
        };
        VirtualizingPanel.SetIsVirtualizing(listView, true);
        VirtualizingPanel.SetVirtualizationMode(listView, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(listView, canContentScroll);
        ScrollViewer.SetVerticalScrollBarVisibility(listView, ScrollBarVisibility.Auto);

        var window = new Window { Width = 600, Height = 300, Content = listView };
        window.Show();
        window.UpdateLayout();

        int count = 0;
        for (int i = 0; i < items.Count; i++)
            if (listView.ItemContainerGenerator.ContainerFromIndex(i) != null) count++;

        window.Close();
        return count;
    }

    [Fact]
    public void Virtualization_KeepsContainerCountSmall()
    {
        int realized = 0;
        RunSta(() => realized = RealizedCount(500, canContentScroll: true));

        _output.WriteLine($"500 项，虚拟化开启后容器数={realized}");
        Assert.True(realized > 0 && realized < 100, $"虚拟化未生效：{realized}");
    }

    [Fact]
    public void WithoutVirtualization_AllContainersAreRealized()
    {
        int realized = 0;
        RunSta(() => realized = RealizedCount(200, canContentScroll: false));

        // 这是修复前的行为，说明 CanContentScroll=False 的代价随条目数线性增长
        _output.WriteLine($"200 项，关闭虚拟化后容器数={realized}");
        Assert.Equal(200, realized);
    }
}
