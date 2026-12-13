using Shortpad.Contracts.Models;
using Shortpad.Windows.MainWindows;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// UI-02 绑定集合的回归测试。
/// 用假数据源验证"集合随页面切换更新、实例稳定、变更能通知"这三条契约，
/// 这些是模板绑定取代代码建控件后必须保持的行为。
/// </summary>
public sealed class ActionRegionBindingTests
{
    [Fact]
    public void Slots_CountMatchesRegionShape()
    {
        var vm = CreateViewModel(pageCount: 1);

        Assert.Equal(12, vm.Global.Slots.Count); // 全局 3 行 × 4 列
        Assert.Equal(16, vm.Common.Slots.Count); // 通用 4 行 × 4 列
    }

    [Fact]
    public void Slots_TrackCurrentPage()
    {
        var data = new FakeDataSource(pageCount: 2);
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "第一页" };
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "第二页" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        Assert.Equal(11, vm.Common.Slots.First().ButtonId);
        Assert.Equal("第一页", vm.Common.Slots.First().Data?.Title);

        Assert.True(vm.Common.SelectPage(1));
        Assert.Equal(111, vm.Common.Slots.First().ButtonId);
        Assert.Equal("第二页", vm.Common.Slots.First().Data?.Title);
    }

    [Fact]
    public void Pages_AreEmptyForSinglePage_AndFilledOtherwise()
    {
        var single = CreateViewModel(pageCount: 1);
        Assert.Empty(single.Common.Pages); // 单页不显示圆点

        var multi = CreateViewModel(pageCount: 3);
        Assert.Equal(3, multi.Common.Pages.Count);
        Assert.Equal(new[] { 0, 1, 2 }, multi.Common.Pages.Select(p => p.Index));
    }

    [Fact]
    public void Slots_InstanceIsStableAcrossRefresh()
    {
        var vm = CreateViewModel(pageCount: 2);
        var original = vm.Common.Slots;

        vm.Common.RefreshPages(pageCountChanged: false);

        // 集合实例必须稳定，否则 ItemsControl 会整体重建
        Assert.Same(original, vm.Common.Slots);
    }

    [Fact]
    public void Slot_RaisesPropertyChanged_OnDataRefresh()
    {
        var data = new FakeDataSource(pageCount: 1);
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "旧标题" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        var slot = vm.Common.Slots.Single(s => s.ButtonId == 111);
        string? changed = null;
        slot.PropertyChanged += (_, e) => changed = e.PropertyName;

        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "新标题" };
        vm.Common.RefreshSlot(111);

        // 没有这条通知，模板绑定的内容不会刷新
        Assert.Equal(nameof(ActionSlotViewModel.Data), changed);
        Assert.Equal("新标题", slot.Data?.Title);
    }

    [Fact]
    public void Region_RaisesPropertyChanged_WhenPageChanges()
    {
        var vm = CreateViewModel(pageCount: 2);
        var names = new List<string?>();
        vm.Common.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        vm.Common.RefreshPages(pageCountChanged: false);

        // 圆点选中态依赖 PageIndex，标题依赖 CurrentPage
        Assert.Contains(nameof(ActionRegionViewModel.PageIndex), names);
        Assert.Contains(nameof(ActionRegionViewModel.CurrentPage), names);
    }

    private static MainWindowViewModel CreateViewModel(int pageCount)
    {
        var data = new FakeDataSource(pageCount);
        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Global.OpenScene(MainWindowViewModel.GlobalTable);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);
        return vm;
    }

    private sealed class FakeDataSource(int pageCount) : IMainWindowDataSource
    {
        public int PageCount { get; } = pageCount;
        public Dictionary<int, ButtonData> Buttons { get; } = new();

        public bool TableExists(string table) => true;
        public int GetPageCount(string table) => PageCount;
        public string? GetPageTitle(string table, int pageIndex) => $"{table}:{pageIndex}";

        public IReadOnlyDictionary<int, ButtonData> GetButtons(string table, int pageIndex) =>
            Buttons.Where(pair => pair.Key / 100 == pageIndex)
                   .ToDictionary(pair => pair.Key, pair => pair.Value);

        public ButtonData? GetButton(string table, int buttonId) =>
            Buttons.TryGetValue(buttonId, out var found) ? found : null;

        public bool ShouldReturnToFirstPage(string table) => false;
        public Appearance? GetAppearance(bool isDarkMode) => new();
        public Convention? GetConventions() => new();
    }
}
