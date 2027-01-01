using Shortpad.Search;
using Shortpad.Services.Search;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Tests;

public sealed class ScopedSearchTests
{
    [Fact]
    public void ProvidersAreOnlyCalledForTheirScope()
    {
        int actions = 0, apps = 0, windows = 0;
        var service = new WindowsSearchService(
            (_, _) => { actions++; return [(new ButtonData { Title = "Editor", ButtonID = 1 }, "global")]; },
            () => { apps++; return [new("Editor", "app", false)]; },
            _ => { windows++; return [new(12, 34, "Editor", "process")]; });
        Assert.Single(service.Query("editor", default));
        Assert.Equal((1, 0, 0), (actions, apps, windows));
        Assert.Single(service.Query("/app editor", default));
        Assert.Equal((1, 1, 0), (actions, apps, windows));
        Assert.Single(service.Query("@process", default));
        Assert.Equal((1, 1, 1), (actions, apps, windows));
        Assert.Empty(service.Query("#", default));
        Assert.Empty(service.Query("/", default));
    }

}
