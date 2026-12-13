using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 动作区分页规则的回归测试。使用替代数据源，不接触真实数据库。
/// </summary>
public class ActionRegionViewModelTests
{
    private static (MainWindowViewModel Vm, FakeDataSource Data) CreateViewModel(int pageCount = 3, bool loop = true)
    {
        var data = new FakeDataSource { PageCount = pageCount, Loop = loop };
        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Global.OpenScene(MainWindowViewModel.GlobalTable);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);
        return (vm, data);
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

    private sealed class FakeDataSource : IMainWindowDataSource
    {
        public int PageCount { get; set; } = 3;
        public bool Loop { get; set; } = true;
        public int PageReads { get; private set; }

        public bool TableExists(string table) => table is "common" or "editor" or "_global";

        public int GetPageCount(string table) => PageCount;

        public string? GetPageTitle(string table, int pageIndex) => $"{table}:{pageIndex}";

        public IReadOnlyDictionary<int, ButtonData> GetButtons(string table, int pageIndex)
        {
            PageReads++;
            return new Dictionary<int, ButtonData>();
        }

        public ButtonData? GetButton(string table, int buttonId) => new() { ButtonID = buttonId };

        public bool ShouldReturnToFirstPage(string table) => table == MainWindowViewModel.DefaultTable;

        public Appearance? GetAppearance(bool isDarkMode) => new();

        public Convention? GetConventions() => new() { LoopPageFlipping = Loop };
    }
}
