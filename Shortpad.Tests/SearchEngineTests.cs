using Shortpad.Search;
using Shortpad.Services.Search;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Tests;

public sealed class SearchEngineTests
{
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
