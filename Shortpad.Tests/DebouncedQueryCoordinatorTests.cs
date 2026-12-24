using Shortpad.Helpers.Common;
using Xunit;

namespace Shortpad.Tests;

public sealed class DebouncedQueryCoordinatorTests
{
    [Fact]
    public void DefaultDelay_Is100Milliseconds()
    {
        Assert.Equal(100, DebouncedQueryCoordinator<string>.DefaultDelayMilliseconds);
    }

    [Fact]
    public async Task SupersededDelay_DoesNotLookUpOrPublish()
    {
        int delayCalls = 0;
        var coordinator = new DebouncedQueryCoordinator<string>(
            token => Interlocked.Increment(ref delayCalls) == 1
                ? Task.Delay(Timeout.Infinite, token)
                : Task.CompletedTask);
        var lookedUp = new List<string>();
        var published = new List<string>();

        string Lookup(string text, CancellationToken token)
        {
            lookedUp.Add(text);
            return text;
        }

        var first = coordinator.RunAsync("old", Lookup, published.Add);
        var second = coordinator.RunAsync("new", Lookup, published.Add);
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(new[] { "new" }, lookedUp);
        Assert.Equal(new[] { "new" }, published);
    }

    [Fact]
    public async Task OlderNonCooperativeLookup_DoesNotPublishOrOverlap()
    {
        var coordinator = new DebouncedQueryCoordinator<string>(_ => Task.CompletedTask);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var published = new List<string>();
        int running = 0;
        int overlap = 0;

        string Lookup(string text, CancellationToken token)
        {
            if (Interlocked.Increment(ref running) > 1)
                Interlocked.Increment(ref overlap);

            try
            {
                if (text == "old")
                {
                    entered.TrySetResult(true);
                    if (!release.Wait(TimeSpan.FromSeconds(10)))
                        throw new TimeoutException("old lookup was not released");
                }
                return text;
            }
            finally
            {
                Interlocked.Decrement(ref running);
            }
        }

        var first = coordinator.RunAsync("old", Lookup, published.Add);
        Task? second = null;
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            second = coordinator.RunAsync("new", Lookup, published.Add);
        }
        finally
        {
            release.Set();
        }
        await Task.WhenAll(first, second!).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(0, overlap);
        Assert.Equal(new[] { "new" }, published);
    }

    [Fact]
    public async Task CancelDuringLookup_DiscardsCompletedResult()
    {
        var coordinator = new DebouncedQueryCoordinator<string>(_ => Task.CompletedTask);
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var published = new List<string>();

        var pending = coordinator.RunAsync("old", (text, _) =>
        {
            entered.TrySetResult(true);
            if (!release.Wait(TimeSpan.FromSeconds(10)))
                throw new TimeoutException("lookup was not released");
            return text;
        }, published.Add);

        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            coordinator.Cancel();
        }
        finally
        {
            release.Set();
        }

        await pending.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Empty(published);
    }

    [Fact]
    public async Task CurrentFailure_PropagatesAndDoesNotPreventNextQuery()
    {
        var coordinator = new DebouncedQueryCoordinator<string>(_ => Task.CompletedTask);
        var published = new List<string>();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            coordinator.RunAsync("broken", (_, _) => throw new InvalidOperationException(), published.Add));
        await coordinator.RunAsync("next", (text, _) => text, published.Add);

        Assert.Equal(new[] { "next" }, published);
    }
}
