using Shortpad.Search;
using Shortpad.Services.Search;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Tests;

public sealed class SearchEngineTests
{
    [Fact]
    public void ActionResultIdentitySurvivesMovingBetweenSlots()
    {
        string uid = Guid.NewGuid().ToString("N");
        var data = new ButtonData { ActionUid = uid, ButtonID = 1, Title = "Editor" };
        var before = new ActionSearchProvider((_, _) => [(data, "old")]);
        string key = Assert.Single(before.GetCandidates("editor", default)).Id;
        var moved = new ButtonData { ActionUid = uid, ButtonID = 8, Title = "Editor" };
        var after = new ActionSearchProvider((_, _) => [(moved, "new")]);
        Assert.Equal(key, Assert.Single(after.GetCandidates("editor", default)).Id);
        var duplicate = new ActionSearchProvider((_, _) => [(data, "old"), (moved, "new")]);
        Assert.Equal(2, duplicate.GetCandidates("editor", default).Select(x => x.Id).Distinct().Count());
    }

    [Fact]
    public void WindowsProviders_KeepActionAndApplicationIdentitySeparate()
    {
        var service = new WindowsSearchService(
            (_, _) => [(new ButtonData { ButtonID = 7, Title = "Editor" }, "_global")],
            () => [new("Editor", "fake-app", false)]);
        var actions = service.Query("editor", default);
        Assert.Single(actions);
        Assert.Equal(7, actions[0].Value.Action?.ButtonID);
        var apps = service.Query("#editor", default);
        Assert.Single(apps);
        Assert.Equal("fake-app", apps[0].Value.Application?.Location);
    }
}
