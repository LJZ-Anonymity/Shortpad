using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;
using Shortpad.Windows.MainWindows;
using System.Windows;
using System.Windows.Controls;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 动作区分页规则的回归测试。使用替代数据源，不接触真实数据库。
/// </summary>
public class ActionRegionViewModelTests
{
    [Fact]
    public void SlotTemplate_FollowsPagingAndDetachesWhenUnloaded()
    {
        WpfTestHost.Run(() =>
        {
            var (vm, data) = CreateViewModel();
            data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "第一页", Location = "one" };
            data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "第二页", Location = "two" };
            vm.Common.RefreshPages(false);
            var window = new MainWindow { DataContext = vm };
            try
            {
                var template = (DataTemplate)window.FindResource("ActionSlotTemplate");
                var button = (Button)template.LoadContent();
                button.DataContext = vm.Common.Slots[0];
                button.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Same(data.Buttons[11], button.Tag);

                vm.Common.SelectPage(1);
                Assert.Same(data.Buttons[111], button.Tag);
                button.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                vm.Common.SelectPage(0);
                Assert.Same(data.Buttons[111], button.Tag);

                button.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Same(data.Buttons[11], button.Tag);
            }
            finally { window.ShutdownResources(); }
        });
    }

    private static (MainWindowViewModel Vm, FakeDataSource Data) CreateViewModel(int pageCount = 3, bool loop = true)
    {
        var data = new FakeDataSource { PageCount = pageCount, Loop = loop };
        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Global.OpenScene(MainWindowViewModel.GlobalTable);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);
        return (vm, data);
    }

    [Fact]
    public void ReloadConventions_LoadsPanelTitleFromDatabase()
    {
        var (vm, data) = CreateViewModel();
        data.PanelTitle = "我的面板";

        vm.ReloadConventions();

        Assert.Equal("我的面板", vm.PanelTitle);
    }

    [Fact]
    public void ReloadConventions_FallsBackToDefault_WhenTitleMissing()
    {
        var (vm, data) = CreateViewModel();
        data.PanelTitle = null; // 老库升级前没有该值

        vm.ReloadConventions();

        Assert.Equal("Shortpad", vm.PanelTitle);
    }

    [Fact]
    public void ReloadConventions_FallsBackToDefault_WhenTitleBlank()
    {
        var (vm, data) = CreateViewModel();
        data.PanelTitle = "   ";

        vm.ReloadConventions();

        // 空白标题会让标题栏看起来像丢内容，必须回退
        Assert.Equal("Shortpad", vm.PanelTitle);
    }

    [Fact]
    public void SelectedBrush_ReturnsSameInstance_ForUnchangedColor()
    {
        var (vm, _) = CreateViewModel();

        // 绑定每次求值都新建画刷会让 Background 不断变化，圆点会持续闪烁
        Assert.Same(vm.SelectedBrush, vm.SelectedBrush);
    }

    [Fact]
    public void UnSelectedBrush_ReturnsSameInstance_ForUnchangedColor()
    {
        var (vm, _) = CreateViewModel();

        Assert.Same(vm.UnSelectedBrush, vm.UnSelectedBrush);
    }

    [Fact]
    public void SelectedBrush_ChangesInstance_WhenColorChanges()
    {
        var (vm, _) = CreateViewModel();
        var before = vm.SelectedBrush;

        vm.ToolbarIconColor = "#FF0000";

        // 颜色变了就必须给新画刷，否则界面停在旧颜色
        Assert.NotSame(before, vm.SelectedBrush);
    }

    [Fact]
    public void Regions_HaveExpectedSlotCounts()
    {
        var (vm, _) = CreateViewModel();

        Assert.Equal(12, vm.Global.CurrentPage!.Slots.Count); // 3 行 × 4 列
        Assert.Equal(16, vm.Common.CurrentPage!.Slots.Count); // 4 行 × 4 列
    }

    [Fact]
    public void MovePage_WrapsInBothDirections_WhenLoopEnabled()
    {
        var (vm, _) = CreateViewModel();

        Assert.True(vm.MovePage(vm.Common, -1));
        Assert.Equal(2, vm.Common.PageIndex);

        Assert.True(vm.MovePage(vm.Common, 1));
        Assert.Equal(0, vm.Common.PageIndex);
    }

    [Fact]
    public void MovePage_ClampsAtEdges_WhenLoopDisabled()
    {
        var (vm, _) = CreateViewModel(loop: false);

        Assert.False(vm.MovePage(vm.Common, -1));
        Assert.Equal(0, vm.Common.PageIndex);
    }

    [Fact]
    public void RevisitingPage_ReusesCachedSnapshot()
    {
        var (vm, data) = CreateViewModel();
        int readsAfterLoad = data.PageReads;

        vm.MovePage(vm.Common, 1);
        vm.MovePage(vm.Common, -1);

        Assert.Equal(readsAfterLoad + 1, data.PageReads); // 只有第一次进入新页时读库
        Assert.Equal(0, vm.Common.PageIndex);
    }

    [Fact]
    public void RefreshPages_ClampsIndex_AfterPageDeletion()
    {
        var (vm, data) = CreateViewModel();
        vm.MovePage(vm.Common, 1);
        vm.MovePage(vm.Common, 1);
        Assert.Equal(2, vm.Common.PageIndex);

        data.PageCount = 2;
        vm.Common.RefreshPages(pageCountChanged: true);

        Assert.Equal(1, vm.Common.PageIndex);
        Assert.Equal(2, vm.Common.PageCount);
    }

    [Fact]
    public void RefreshPages_FallsBackToOnePage_WhenSceneBecomesEmpty()
    {
        var (vm, data) = CreateViewModel();

        data.PageCount = 0;
        vm.Common.RefreshPages(pageCountChanged: true);

        Assert.Equal(1, vm.Common.PageCount);
        Assert.Equal(0, vm.Common.PageIndex);
    }

    [Fact]
    public void TrySwitchCommonScene_IsBlockedWhileLocked()
    {
        var (vm, _) = CreateViewModel();
        vm.IsLocked = true;

        Assert.False(vm.TrySwitchCommonScene("editor"));
        Assert.Equal(MainWindowViewModel.DefaultTable, vm.Common.Table);
    }

    [Fact]
    public void Slots_CarryTableOnFirstRender()
    {
        // 格位首次渲染时容器尚未生成，走的是 SetCurrentPage 里新建格位的分支。
        // 那里若漏设 Table，格位会一直保持空串，右键菜单取到的表名为空，
        // 删除动作时又会因表名为空直接抛异常，表现为「删除不掉动作」。
        var (vm, _) = CreateViewModel();

        Assert.NotEmpty(vm.Common.Slots);
        Assert.All(vm.Common.Slots, slot =>
            Assert.Equal(MainWindowViewModel.DefaultTable, slot.Table));

        Assert.NotEmpty(vm.Global.Slots);
        Assert.All(vm.Global.Slots, slot =>
            Assert.Equal(MainWindowViewModel.GlobalTable, slot.Table));
    }

    [Fact]
    public void Slots_CarryTableAfterPageSwitch()
    {
        // 翻页走的是复用分支，Table 也要跟着区域走
        var (vm, _) = CreateViewModel();
        Assert.True(vm.Common.SelectPage(1));

        Assert.All(vm.Common.Slots, slot =>
            Assert.Equal(MainWindowViewModel.DefaultTable, slot.Table));
    }

    [Fact]
    public void Slots_CarryNewTableAfterSceneSwitch()
    {
        // 切换场景后格位集合可能整体重建，新格位同样要带正确的表名
        var (vm, _) = CreateViewModel();
        Assert.True(vm.TrySwitchCommonScene("editor"));

        Assert.All(vm.Common.Slots, slot => Assert.Equal("editor", slot.Table));
    }

    [Fact]
    public void GlobalJump_DoesNotChangeCommonScene()
    {
        var (vm, _) = CreateViewModel();
        vm.TrySwitchCommonScene("editor");

        Assert.True(vm.OpenActionPage(MainWindowViewModel.GlobalTable, 1));
        Assert.Equal(1, vm.Global.PageIndex);
        Assert.Equal("editor", vm.Common.Table);
        Assert.Equal(0, vm.Common.PageIndex);
    }

    [Fact]
    public void ExplicitCommonJump_WorksWhileLocked()
    {
        var (vm, _) = CreateViewModel();
        vm.IsLocked = true;

        Assert.True(vm.OpenActionPage("common", 2));
        Assert.Equal("common", vm.Common.Table);
        Assert.Equal(2, vm.Common.PageIndex);
    }

    [Fact]
    public void AutoReturn_SendsOnlyCommonRegionHome()
    {
        var (vm, _) = CreateViewModel();
        vm.MovePage(vm.Global, 1);
        vm.MovePage(vm.Common, 1);

        Assert.False(vm.Global.ReturnToFirstPageOnHide()); // 全局区不参与自动返回
        Assert.True(vm.Common.ReturnToFirstPageOnHide());

        Assert.Equal(1, vm.Global.PageIndex);
        Assert.Equal(0, vm.Common.PageIndex);
    }

    [Fact]
    public void RefreshSlot_UpdatesKnownSlotsAndIgnoresOtherPages()
    {
        var (vm, _) = CreateViewModel();

        var slot = vm.Common.RefreshSlot(11); // 第 0 页首格
        Assert.NotNull(slot);
        Assert.Equal(11, slot!.Data?.ButtonID);

        Assert.Null(vm.Common.RefreshSlot(111)); // 属于第 1 页，不在当前页缓存中
    }

    [Fact]
    public void DeletedAction_DoesNotReappearAfterPaging()
    {
        // 复现「删除后立刻消失、切页再切回来又出现、重启才真正消失」。
        // 原因是删除只改了实时格位，_pages 里的分页快照仍是旧数据，
        // 切回来时 SelectPage 直接复用快照，被删的动作就复活了。
        var data = new FakeDataSource { PageCount = 2, ReturnNullForMissing = true };
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "待删除" };
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "第二页首格" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);
        Assert.Equal("待删除", vm.Common.Slots.First().Data?.Title);

        // 模拟数据库中删除该动作，再走界面的刷新入口
        data.Buttons.Remove(11);
        var slot = vm.Common.RefreshSlot(11);
        Assert.NotNull(slot);
        Assert.Null(slot!.Data); // 界面上立即消失

        // 切到第 1 页再切回来
        Assert.True(vm.Common.SelectPage(1));
        Assert.True(vm.Common.SelectPage(0));

        Assert.Null(vm.Common.Slots.First().Data); // 不应复活
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RefreshSlot_UpdatesCachedOtherPage_WithoutChangingCurrentPage(bool deleted)
    {
        var data = new FakeDataSource { PageCount = 2, ReturnNullForMissing = true };
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "源动作" };
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "当前页" };
        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);
        Assert.True(vm.Common.SelectPage(1));
        var currentPage = vm.Common.CurrentPage;
        var currentSlot = vm.Common.Slots[0];
        var currentData = currentSlot.Data;
        int reads = data.PageReads;

        if (deleted) data.Buttons.Remove(11);
        else data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "更新后的源动作" };

        Assert.Null(vm.Common.RefreshSlot(11));
        Assert.Same(currentPage, vm.Common.CurrentPage);
        Assert.Same(currentSlot, vm.Common.Slots[0]);
        Assert.Same(currentData, currentSlot.Data);
        Assert.Equal(1, vm.Common.PageIndex);

        Assert.True(vm.Common.SelectPage(0));
        Assert.Equal(reads, data.PageReads);
        Assert.Equal(deleted ? null : "更新后的源动作", vm.Common.Slots[0].Data?.Title);
    }

    [Fact]
    public void DeletedAction_DoesNotReappearAfterScheduledRefreshAndPaging()
    {
        // 更贴近真实时序：删除后界面先走 RefreshSlot 立即清空，
        // 随后 ActionPageChanged 会在后台调度一次 RefreshPages。
        // 这里把两步都跑一遍，确认无论哪条先执行，切页回来都不能复活。
        var data = new FakeDataSource { PageCount = 2, ReturnNullForMissing = true };
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "待删除" };
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "第二页首格" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        data.Buttons.Remove(11);
        vm.Common.RefreshSlot(11);
        vm.Common.RefreshPages(pageCountChanged: false);

        Assert.Null(vm.Common.Slots.First().Data);

        Assert.True(vm.Common.SelectPage(1));
        Assert.True(vm.Common.SelectPage(0));
        Assert.Null(vm.Common.Slots.First().Data);
    }

    [Fact]
    public void SlotUpdate_IsVisibleWithoutPaging()
    {
        // 反向确认：更新内容时同样要能读到新数据
        var data = new FakeDataSource { PageCount = 2 };
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "旧标题" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "新标题" };
        Assert.Equal("新标题", vm.Common.RefreshSlot(11)?.Data?.Title);

        Assert.True(vm.Common.SelectPage(1));
        Assert.True(vm.Common.SelectPage(0));
        Assert.Equal("新标题", vm.Common.Slots.First().Data?.Title);
    }

    [Fact]
    public void Slots_CollectionTracksCurrentPageAndContent()
    {
        var data = new FakeDataSource { PageCount = 2 };
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "第一页首格" };
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "第二页首格" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        // 绑定集合必须与当前页格位一致，模板依赖它生成控件
        Assert.Equal(16, vm.Common.Slots.Count);
        Assert.Equal(11, vm.Common.Slots.First().ButtonId); // 第 0 页首格 = 0*100 + 1*10 + 1
        Assert.Equal("第一页首格", vm.Common.Slots.First().Data?.Title);

        Assert.True(vm.Common.SelectPage(1));
        Assert.Equal(111, vm.Common.Slots.First().ButtonId);
        Assert.Equal("第二页首格", vm.Common.Slots.First().Data?.Title);

        // 集合实例保持稳定，翻页不应触发 ItemsControl 整体重建
        Assert.Same(vm.Common.Slots, vm.Common.Slots);
    }

    [Fact]
    public void Slots_ReuseSameInstances_WhenPaging()
    {
        var data = new FakeDataSource { PageCount = 3 };
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "第一页" };
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "第二页" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        var firstBefore = vm.Common.Slots[0];
        vm.Common.SelectPage(1);

        // 翻页复用同一批格位对象，容器才能复用，滚动才不会卡顿
        Assert.Same(firstBefore, vm.Common.Slots[0]);
        Assert.Equal(111, firstBefore.ButtonId);
        Assert.Equal("第二页", firstBefore.Data?.Title);
    }

    [Fact]
    public void RefreshSlot_UpdatesReusedInstance_AfterPaging()
    {
        var data = new FakeDataSource { PageCount = 2 };
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "旧" };
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "第二页" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        var slot = vm.Common.Slots[0];
        vm.Common.SelectPage(1);

        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "新" };
        vm.Common.RefreshSlot(111);

        // 复用的格位对象必须仍然能被刷新到
        Assert.Equal("新", slot.Data?.Title);
    }

    [Fact]
    public void RefreshSlot_IgnoresOtherPage()
    {
        var data = new FakeDataSource { PageCount = 2 };
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "第一页" };
        data.Buttons[111] = new ButtonData { ButtonID = 111, Title = "第二页" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        // 当前页为第 0 页，刷新第 1 页的格位不应命中
        Assert.Null(vm.Common.RefreshSlot(111));
    }

    [Fact]
    public void Pages_CollectionMatchesPageCountAndHidesForSinglePage()
    {
        var single = new FakeDataSource { PageCount = 1 };
        var vmSingle = new MainWindowViewModel(single, isDarkMode: false, isPinned: false, isLocked: false);
        vmSingle.Common.OpenScene(MainWindowViewModel.DefaultTable);

        // 只有一页时不显示分页圆点
        Assert.Empty(vmSingle.Common.Pages);

        var multi = new FakeDataSource { PageCount = 4 };
        var vmMulti = new MainWindowViewModel(multi, isDarkMode: false, isPinned: false, isLocked: false);
        vmMulti.Common.OpenScene(MainWindowViewModel.DefaultTable);

        Assert.Equal(4, vmMulti.Common.Pages.Count);
        Assert.Equal(new[] { 0, 1, 2, 3 }, vmMulti.Common.Pages.Select(p => p.Index));
    }

    [Fact]
    public void Pages_InitialSelectionIsCorrectWithoutPaging()
    {
        var vm = new MainWindowViewModel(new FakeDataSource { PageCount = 4 }, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        // 初始打开就必须标出当前页。曾因靠遍历可视树刷色，
        // 容器未生成时选中态丢失，只有翻页后才恢复。
        Assert.Equal(new[] { true, false, false, false }, vm.Common.Pages.Select(p => p.IsSelected));
    }

    [Fact]
    public void Pages_SelectionFollowsPageChange()
    {
        var vm = new MainWindowViewModel(new FakeDataSource { PageCount = 4 }, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);
        vm.Common.SelectPage(2);

        Assert.Equal(new[] { false, false, true, false }, vm.Common.Pages.Select(p => p.IsSelected));
    }

    [Fact]
    public void Pages_RaisePropertyChanged_WhenSelectionMoves()
    {
        var vm = new MainWindowViewModel(new FakeDataSource { PageCount = 3 }, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        var target = vm.Common.Pages[2];
        var names = new List<string?>();
        target.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        vm.Common.SelectPage(2);

        // 模板依赖这条通知切换圆点颜色
        Assert.Contains(nameof(ActionPageItemViewModel.IsSelected), names);
    }

    [Fact]
    public void SlotData_RaisesPropertyChanged_SoTemplateRefreshes()
    {
        var data = new FakeDataSource();
        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "旧标题" };

        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        var slot = vm.Common.Slots.First();
        string? changed = null;
        slot.PropertyChanged += (_, args) => changed = args.PropertyName;

        data.Buttons[11] = new ButtonData { ButtonID = 11, Title = "新标题" };
        vm.Common.RefreshSlot(11);

        // 没有通知，模板绑定的内容就不会更新
        Assert.Equal(nameof(ActionSlotViewModel.Data), changed);
        Assert.Equal("新标题", slot.Data?.Title);
    }

    [Fact]
    public void Region_RaisesPropertyChanged_WhenPageChanges()
    {
        var (vm, _) = CreateViewModel(pageCount: 2);
        var names = new List<string?>();
        vm.Common.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        vm.Common.RefreshPages(pageCountChanged: false);
        // 圆点选中态依赖 PageIndex，标题文案依赖 CurrentPage，两者都必须通知
        Assert.Contains(nameof(ActionRegionViewModel.PageIndex), names);
        Assert.Contains(nameof(ActionRegionViewModel.CurrentPage), names);
    }

    private sealed class FakeDataSource : IMainWindowDataSource
    {
        public int PageCount { get; set; } = 3;
        public bool Loop { get; set; } = true;
        public int PageReads { get; private set; }

        /// <summary>按按钮 ID 提供的测试数据，用于验证格位内容映射</summary>
        public Dictionary<int, ButtonData> Buttons { get; } = new();

        public bool TableExists(string table) => table is "common" or "editor" or "_global";

        public int GetPageCount(string table) => PageCount;

        public string? GetPageTitle(string table, int pageIndex) => $"{table}:{pageIndex}";

        public IReadOnlyDictionary<int, ButtonData> GetButtons(string table, int pageIndex)
        {
            PageReads++;
            return Buttons
                .Where(pair => pair.Key / 100 == pageIndex)
                .ToDictionary(pair => pair.Key, pair => pair.Value);
        }

        /// <summary>置为 true 时模拟真实库：查不到即返回 null（删除后的状态）</summary>
        public bool ReturnNullForMissing { get; set; }

        public ButtonData? GetButton(string table, int buttonId) =>
            Buttons.TryGetValue(buttonId, out var data) ? data
            : ReturnNullForMissing ? null
            : new() { ButtonID = buttonId };

        public bool ShouldReturnToFirstPage(string table) => table == MainWindowViewModel.DefaultTable;

        public Appearance? GetAppearance(bool isDarkMode) => new();

        public Convention? GetConventions() => new() { LoopPageFlipping = Loop, PanelTitle = PanelTitle! };

        /// <summary>供标题测试指定返回值，null 表示模拟老库没有该配置</summary>
        public string? PanelTitle { get; set; }
    }
}
