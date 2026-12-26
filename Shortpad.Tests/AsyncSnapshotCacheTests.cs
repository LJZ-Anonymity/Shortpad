using Shortpad.Search;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

public sealed class AsyncSnapshotCacheTests
{
    [Fact]
    public async Task SharesLoadsAndRetriesFailures()
    {
        int calls = 0;
        var cache = new AsyncSnapshotCache<string>(() => Interlocked.Increment(ref calls) == 1
            ? Task.FromException<string>(new IOException()) : Task.FromResult("ok"));
        await Assert.ThrowsAsync<IOException>(() => cache.GetAsync());
        var results = await Task.WhenAll(cache.GetAsync(), cache.GetAsync());
        Assert.All(results, value => Assert.Equal("ok", value));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task InvalidationRejectsInFlightOldResult()
    {
        var first = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var cache = new AsyncSnapshotCache<string>(() =>
        {
            if (Interlocked.Increment(ref calls) != 1) return Task.FromResult("new");
            started.SetResult();
            return first.Task;
        });
        var pending = cache.GetAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cache.Invalidate();
        first.SetResult("old");
        Assert.Equal("new", await pending);
        Assert.True(cache.TryGet(out var value));
        Assert.Equal("new", value);
    }
}
