using Shortpad.Database.Core;
using Shortpad.Managers;
using Shortpad.Models;
using Xunit;

namespace Shortpad.Tests;

[Collection(SharedDatabaseCollection.Name)]
public sealed class ProcessSceneIndexTests : IDisposable
{
    private readonly ActionPageDatabase _pages = new();
    private readonly List<string> _tables = new();

    public void Dispose()
    {
        foreach (string table in _tables)
            _pages.DeleteScene(table);
        _pages.Dispose();
    }

    [Fact]
    public void Match_UsesSceneTagAndNormalizedProcessPath()
    {
        string table = CreateScene(@"C:\Tools\Demo.App.exe");
        string path = ProcessSceneIndex.NormalizeProcessPath("\"c:/tools/demo.app.exe\"");

        Assert.True(ProcessSceneIndex.IsLoaded);
        Assert.True(ProcessSceneIndex.TryMatch(table, path));
        Assert.False(ProcessSceneIndex.TryMatch(table, ProcessSceneIndex.NormalizeProcessPath(@"D:\Tools\Demo.App.exe")));
        Assert.False(ProcessSceneIndex.TryMatch("other-process", path));
    }

    [Fact]
    public void SceneMutations_RefreshIndexImmediately()
    {
        string table = CreateScene(@"C:\Apps\Old.exe");
        string oldPath = ProcessSceneIndex.NormalizeProcessPath(@"C:\Apps\Old.exe");
        string newPath = ProcessSceneIndex.NormalizeProcessPath(@"C:\Apps\New.exe");
        Assert.True(ProcessSceneIndex.TryMatch(table, oldPath));

        _pages.UpdateSceneTable(new SceneData
        {
            SceneTag = table,
            SceneName = table,
            SceneProcess = @"C:\Apps\New.exe",
            SceneCount = 1
        });

        Assert.False(ProcessSceneIndex.TryMatch(table, oldPath));
        Assert.True(ProcessSceneIndex.TryMatch(table, newPath));

        _pages.UpdateSceneCount(table, 0);
        Assert.False(ProcessSceneIndex.TryMatch(table, newPath));

        _pages.UpdateSceneCount(table, 1);
        Assert.True(ProcessSceneIndex.TryMatch(table, newPath));

        _pages.DeleteScene(table);
        _tables.Remove(table);
        Assert.False(ProcessSceneIndex.TryMatch(table, newPath));
    }

    [Fact]
    public void EmptyScene_IsNotIndexed()
    {
        string table = "scene_" + Guid.NewGuid().ToString("N")[..8];
        _tables.Add(table);
        _pages.CreateAndInitTable(table, "", table, @"C:\Apps\Empty.exe");
        string path = ProcessSceneIndex.NormalizeProcessPath(@"C:\Apps\Empty.exe");

        Assert.False(ProcessSceneIndex.TryMatch(table, path));

        _pages.UpdateSceneCount(table, 1);
        Assert.True(ProcessSceneIndex.TryMatch(table, path));
    }

    private string CreateScene(string processPath)
    {
        string table = "scene_" + Guid.NewGuid().ToString("N")[..8];
        _tables.Add(table);
        _pages.CreateAndInitTable(table, "", table, processPath);
        _pages.UpdateSceneCount(table, 1);
        return table;
    }
}
