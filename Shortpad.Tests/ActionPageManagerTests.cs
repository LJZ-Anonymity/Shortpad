using Shortpad.Database.Core;
using Shortpad.Managers;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 动作页用例的回归测试。
/// ActionPageManager 不引用任何 Window 或控件，因此这些流程可以直接验证，
/// 不需要真的打开"场景与动作"窗口。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public sealed class ActionPageManagerTests : IDisposable
{
    private readonly ActionPageManager _manager = new();
    private readonly ActionPageDatabase _pages = new();
    private readonly ButtonDatabase _buttons = new();

    private static string NewTable() => "scene_" + Guid.NewGuid().ToString("N")[..8];

    private void EnsureScene(string table)
    {
        if (_pages.SceneExists(table)) return;
        _pages.CreateAndInitTable(table, "", table, "");
    }

    public void Dispose()
    {
        _manager.Dispose();
        _pages.Dispose();
        _buttons.Dispose();
    }

    [Fact]
    public void AddPage_ToEmptyScene_CreatesTablesAndFirstPage()
    {
        string table = NewTable();
        EnsureScene(table);

        var result = _manager.AddPage(table, 0);

        Assert.Equal(ActionPageResult.Success, result);
        Assert.Equal(1, _pages.GetSceneData(table)?.SceneCount);
        Assert.NotNull(_pages.GetActionPageData(table, 0));
        Assert.True(_buttons.TableExists(table));
    }

    [Fact]
    public void AddPage_IncrementsSceneCountAndNamesPage()
    {
        string table = NewTable();
        EnsureScene(table);

        _manager.AddPage(table, 0);
        _manager.AddPage(table, 1);

        Assert.Equal(2, _pages.GetSceneData(table)?.SceneCount);
        Assert.NotNull(_pages.GetActionPageData(table, 1));
    }

    [Fact]
    public void AddPage_RejectsWhenAtLimit()
    {
        string table = NewTable();
        EnsureScene(table);

        // 上限为 10 页，第 11 次新增应被拒绝且不再改动数据
        for (int i = 0; i < ActionPageManager.MaxPageCount; i++)
            Assert.Equal(ActionPageResult.Success, _manager.AddPage(table, i));

        Assert.Equal(ActionPageResult.ReachedLimit, _manager.AddPage(table, 10));
        Assert.Equal(10, _pages.GetSceneData(table)?.SceneCount);
    }

    [Fact]
    public void DeletePage_RemovesPageAndDecrementsCount()
    {
        string table = NewTable();
        EnsureScene(table);
        _manager.AddPage(table, 0);
        _manager.AddPage(table, 1);
        _manager.AddPage(table, 2);

        var result = _manager.DeletePage(table, 1, 3);

        Assert.Equal(ActionPageResult.Success, result);
        Assert.Equal(2, _pages.GetSceneData(table)?.SceneCount);
    }

    [Fact]
    public void DeletePage_ReindexesRemainingPages()
    {
        string table = NewTable();
        EnsureScene(table);

        _manager.AddPage(table, 0);
        _manager.AddPage(table, 1);
        _manager.AddPage(table, 2);

        // 删中间页之后，后面的页要前移，不能留下空索引
        _manager.DeletePage(table, 1, 3);

        Assert.NotNull(_pages.GetActionPageData(table, 0));
        Assert.NotNull(_pages.GetActionPageData(table, 1));
        Assert.Null(_pages.GetActionPageData(table, 2));
    }

    [Fact]
    public void DeletePage_LastPage_DropsTables()
    {
        string table = NewTable();
        EnsureScene(table);
        _manager.AddPage(table, 0);

        _manager.DeletePage(table, 0, 1);

        Assert.Equal(0, _pages.GetSceneData(table)?.SceneCount);
        Assert.False(_buttons.TableExists(table));
    }

    [Fact]
    public void DeletePage_OutOfRange_ReturnsNotFound()
    {
        string table = NewTable();
        EnsureScene(table);
        _manager.AddPage(table, 0);

        Assert.Equal(ActionPageResult.NotFound, _manager.DeletePage(table, 5, 1));
        Assert.Equal(1, _pages.GetSceneData(table)?.SceneCount);
    }

    [Fact]
    public void SwapPages_ExchangesContent()
    {
        string table = NewTable();
        EnsureScene(table);
        _manager.AddPage(table, 0);
        _manager.AddPage(table, 1);

        // 给两页不同的名字，交换后应互换
        var first = _pages.GetActionPageData(table, 0);
        var second = _pages.GetActionPageData(table, 1);

        var result = _manager.SwapPages(table, 0, 1);

        Assert.Equal(ActionPageResult.Success, result);
        Assert.Equal(second?.ActionPageName, _pages.GetActionPageData(table, 0)?.ActionPageName);
        Assert.Equal(first?.ActionPageName, _pages.GetActionPageData(table, 1)?.ActionPageName);
    }

    [Fact]
    public void SwapPages_SameIndex_ReportsNoChange()
    {
        string table = NewTable();
        EnsureScene(table);
        _manager.AddPage(table, 0);

        // 同一个位置交换没有任何意义，不应写库
        Assert.Equal(ActionPageResult.NoChange, _manager.SwapPages(table, 0, 0));
    }

    [Fact]
    public void BuildDefaultName_FollowsSceneConvention()
    {
        Assert.Equal("默认全局动作页", _manager.BuildDefaultName("_global", 0));
        Assert.Equal("默认", _manager.BuildDefaultName("common", 3));
        Assert.Equal("桌面 #2", _manager.BuildDefaultName("desktop", 2));
        Assert.Equal("任务栏 #4", _manager.BuildDefaultName("taskbar", 4));
    }
}
