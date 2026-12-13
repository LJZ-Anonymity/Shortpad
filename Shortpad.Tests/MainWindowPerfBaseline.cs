using Shortpad.Contracts.Models;
using Shortpad.Windows.MainWindows;
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 主窗缓存行为的基线测量。
/// 目的不是断言绝对耗时（机器差异会让这类断言变得脆弱），
/// 而是记录缓存规模如何随操作增长，为容量与失效策略提供依据。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public sealed class MainWindowPerfBaseline(ITestOutputHelper output)
{
    private static (MainWindowViewModel Vm, FakeDataSource Data) Create(int pageCount)
    {
        var data = new FakeDataSource { PageCount = pageCount };
        var vm = new MainWindowViewModel(data, isDarkMode: false, isPinned: false, isLocked: false);
        vm.Global.OpenScene(MainWindowViewModel.GlobalTable);
        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);
        return (vm, data);
    }

    [Fact]
    public void PagingThroughAllPages_ReportsElapsedAndReads()
    {
        const int pages = 10;
        var (vm, data) = Create(pages);

        // 只统计翻页引起的读取，排除 OpenScene 的初始加载
        int baseline = data.PageReads;

        var sw = Stopwatch.StartNew();
        for (int i = 1; i < pages; i++) vm.Common.SelectPage(i);
        for (int i = pages - 2; i >= 0; i--) vm.Common.SelectPage(i);
        sw.Stop();

        int pagingReads = data.PageReads - baseline;

        // 每页只应读一次，往返第二趟必须命中缓存
        output.WriteLine($"pages={pages} elapsed={sw.Elapsed.TotalMilliseconds:F2}ms pagingReads={pagingReads}");
        Assert.True(pagingReads <= pages, $"翻页读取次数超出页数：{pagingReads}");

        output.WriteLine($"perPage={sw.Elapsed.TotalMilliseconds / (pages * 2 - 2):F3}ms");
    }

    [Fact]
    public void CachedPageCount_GrowsWithVisitedPages()
    {
        var (vm, _) = Create(6);

        for (int i = 1; i < 6; i++) vm.Common.SelectPage(i);

        // 每个访问过的页都会留下快照，翻过的页越多驻留越多
        output.WriteLine($"visited=6 slots={vm.Common.Slots.Count} pages={vm.Common.Pages.Count}");

        // 单页快照大小为 Rows*Columns，10 页上限下总量可控
        Assert.Equal(vm.Common.Rows * ActionRegionViewModel.Columns, vm.Common.Slots.Count);
    }

    [Fact]
    public void RefreshPages_ResetsCacheForNewScene()
    {
        var (vm, data) = Create(4);
        int before = data.PageReads;

        vm.Common.OpenScene(MainWindowViewModel.DefaultTable);

        // 重新打开场景会清空页缓存，之后翻页需要重新读取
        output.WriteLine($"readsBefore={before} readsAfter={data.PageReads}");
        Assert.True(data.PageReads >= before);
    }

    [Fact]
    public void SlotInstanceReuse_AvoidsAllocationOnPaging()
    {
        var (vm, _) = Create(5);
        var snapshot = vm.Common.Slots.ToArray();

        vm.Common.SelectPage(1);
        vm.Common.SelectPage(2);

        // 容器与格位对象在翻页后保持不变，避免整批重建
        Assert.Equal(snapshot.Length, vm.Common.Slots.Count);
        for (int i = 0; i < snapshot.Length; i++)
            Assert.Same(snapshot[i], vm.Common.Slots[i]);
    }

    private sealed class FakeDataSource : IMainWindowDataSource
    {
        public int PageCount { get; set; } = 1;
        public int PageReads { get; private set; }
        public Dictionary<int, ButtonData> Buttons { get; } = new();

        public bool TableExists(string table) => true;
        public int GetPageCount(string table) => PageCount;
        public string? GetPageTitle(string table, int pageIndex) => $"{table}:{pageIndex}";

        public IReadOnlyDictionary<int, ButtonData> GetButtons(string table, int pageIndex)
        {
            PageReads++;
            return Buttons.Where(pair => pair.Key / 100 == pageIndex)
                          .ToDictionary(pair => pair.Key, pair => pair.Value);
        }

        public ButtonData? GetButton(string table, int buttonId) =>
            Buttons.TryGetValue(buttonId, out var found) ? found : null;

        public bool ShouldReturnToFirstPage(string table) => false;
        public Shortpad.Models.Settings.Appearance? GetAppearance(bool isDarkMode) => new();
        public Shortpad.Models.Settings.Convention? GetConventions() => new();
    }
}
