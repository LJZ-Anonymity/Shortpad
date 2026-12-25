using Shortpad.Search;
using Shortpad.Services.Search;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Tests;

public sealed class ScopedSearchTests
{
    [Theory]
    [InlineData("editor", SearchScope.Actions, "editor")]
    [InlineData("#editor", SearchScope.Applications, "editor")]
    [InlineData("＃编辑", SearchScope.Applications, "编辑")]
    [InlineData("/APP editor", SearchScope.Applications, "editor")]
    [InlineData("@title", SearchScope.Windows, "title")]
    [InlineData("＠标题", SearchScope.Windows, "标题")]
    [InlineData("／win title", SearchScope.Windows, "title")]
    [InlineData("*title", SearchScope.Windows, "title")]
    [InlineData("/", SearchScope.ScopePicker, "")]
    [InlineData(@"\#name", SearchScope.Actions, "#name")]
    [InlineData("https://example.com/a?q=1", SearchScope.Actions, "https://example.com/a?q=1")]
    [InlineData("/apple", SearchScope.Actions, "/apple")]
    [InlineData("#", SearchScope.Applications, "")]
    public void ParsesScopes(string input, SearchScope scope, string text)
        => Assert.Equal(new ScopedSearchQuery(scope, text), ScopedSearchQuery.Parse(input));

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

    [Fact]
    public void SnapshotInvalidationDuringLoadCannotPublishOldData()
    {
        int loads = 0;
        SearchSnapshotCache<string>? cache = null;
        cache = new(_ => { if (++loads == 1) cache!.Invalidate(); return loads.ToString(); });
        Assert.Equal("2", cache.Get(default));
        Assert.Equal("2", cache.Get(default));
        cache.Invalidate();
        Assert.Equal("3", cache.Get(default));
        Assert.Throws<OperationCanceledException>(() => cache.Get(new CancellationToken(true)));
    }
}
