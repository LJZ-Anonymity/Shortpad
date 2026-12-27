using Shortpad.Search;
using Shortpad.Services.Search;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Tests;

public sealed class SearchEngineTests
{
    private sealed class Provider(string id, params SearchCandidate<string>[] candidates) : ISearchProvider<string>
    {
        public string Id => id;
        public IEnumerable<SearchCandidate<string>> GetCandidates(string query, CancellationToken cancellationToken)
            => candidates;
    }

    private sealed class CancelingProvider(CancellationTokenSource source) : ISearchProvider<string>
    {
        public string Id => "canceling";
        public IEnumerable<SearchCandidate<string>> GetCandidates(string query, CancellationToken cancellationToken)
        {
            yield return new("1", "Editor", "", "first");
            source.Cancel();
            yield return new("2", "Editor", "", "second");
        }
    }

    [Fact]
    public void CancellationDuringEnumeration_DiscardsPartialResults()
    {
        using var source = new CancellationTokenSource();
        var engine = new SearchEngine<string>([new CancelingProvider(source)]);
        Assert.Empty(engine.Query("editor", 5, source.Token));
    }

    [Fact]
    public void TopK_IsStableAndDeduplicatesProviderIds()
    {
        var engine = new SearchEngine<string>([
            new Provider("actions", new("1", "Editor", "", "first"), new("1", "Editor", "", "duplicate"),
                new("2", "Editor Plus", "", "prefix"), new("3", "Text Editor", "", "contains")),
            new Provider("apps", new SearchCandidate<string>("1", "Editor", "", "app"))
        ]);
        var hits = engine.Query("editor", 2, default);
        Assert.Equal(2, hits.Count);
        Assert.All(hits, hit => Assert.Equal(0, hit.Score));
        Assert.Equal(2, hits.Select(x => x.Id).Distinct().Count());
        Assert.Equal(hits.Select(x => x.Id), engine.Query("editor", 2, default).Select(x => x.Id));
        Assert.Empty(engine.Query(" ", 5, default));
        Assert.Empty(engine.Query("editor", 2, new CancellationToken(true)));
    }

    [Theory]
    [InlineData("Visual Studio", "vs", 21)]
    [InlineData("Visual Studio", "studio", 2)]
    [InlineData("Visual Studio", "Visual", 1)]
    public void Matcher_RanksExactPrefixSubstringAndSubsequence(string title, string query, int expected)
    {
        Assert.Equal(expected, SearchMatcher.Score(title, query));
    }

    [Theory]
    [InlineData("中国设置", "zgsz")]
    [InlineData("中国设置", "zhongguo")]
    public void Matcher_SupportsPinyinAndInitials(string title, string query)
    {
        Assert.NotNull(SearchMatcher.Score(title, query));
    }

    [Theory]
    [InlineData("中国 VS 设置", "VS", 2)]
    [InlineData("Visual Studio", "Visual Studio", 0)]
    [InlineData("Text Editor Plus", "Editor Text", 3)]
    public void Matcher_DirectMatchOutranksAliases(string title, string query, int score)
    {
        Assert.Equal(score, SearchMatcher.Score(title, query, [query]));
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
