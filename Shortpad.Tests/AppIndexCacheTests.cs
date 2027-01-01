using Shortpad.Managers.Platform;
using Shortpad.Models;
using Shortpad.Search;
using Xunit;

namespace Shortpad.Tests;

public sealed class AppIndexCacheTests
{
    [Fact]
    public async Task SecondLoad_IsServedFromSharedCache()
    {
        int calls = 0;
        var cache = new AsyncSnapshotCache<List<AppInfo>>(() =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new List<AppInfo> { new() { Name = "Fixture", Location = "fixture" } });
        });
        var first = await new AppManager(cache).LoadAllApplicationsAsync();
        var second = await new AppManager(cache).LoadAllApplicationsAsync();

        Assert.Equal(1, calls);
        Assert.Equal(Assert.Single(first), Assert.Single(second));
        Assert.NotSame(first, second);

        first.Clear();
        Assert.Single(await new AppManager(cache).LoadAllApplicationsAsync());
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task ClearCache_ForcesRebuild()
    {
        int calls = 0;
        var cache = new AsyncSnapshotCache<List<AppInfo>>(() =>
        {
            int generation = Interlocked.Increment(ref calls);
            return Task.FromResult(new List<AppInfo> { new() { Name = $"Fixture {generation}", Location = "fixture" } });
        });
        var first = new AppManager(cache);
        Assert.Equal("Fixture 1", Assert.Single(await first.LoadAllApplicationsAsync()).Name);
        first.ClearCache();
        Assert.Equal("Fixture 2", Assert.Single(await new AppManager(cache).LoadAllApplicationsAsync()).Name);
        Assert.Equal(2, calls);
    }
}
