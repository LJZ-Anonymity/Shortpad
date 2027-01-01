using Shortpad.Search;
using Xunit;

namespace Shortpad.Search.Tests;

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
