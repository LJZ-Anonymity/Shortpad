using Shortpad.Input;
using Xunit;

namespace Shortpad.Tests;

public sealed class OrderedInputQueueTests
{
    [Fact]
    public async Task ProcessesInOrderAndContinuesAfterFailure()
    {
        var seen = new List<int>();
        var errors = new List<Exception>();
        var queue = new OrderedInputQueue(errors.Add);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        queue.Post(() => seen.Add(1));
        queue.Post(() => throw new InvalidOperationException());
        queue.Post(() => { seen.Add(2); done.SetResult(); });
        await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        queue.Stop();
        await queue.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(new[] { 1, 2 }, seen);
        Assert.Single(errors);
        Assert.False(queue.Post(() => { }));
    }

    [Fact]
    public async Task StopDiscardsPendingWorkWithoutWaitingForCurrentHandler()
    {
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = new OrderedInputQueue(_ => { });
        bool ran = false;
        queue.Post(() => { entered.SetResult(); release.Wait(TimeSpan.FromSeconds(5)); });
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            queue.Post(() => ran = true);
            queue.Stop();
        }
        finally { release.Set(); queue.Stop(); }
        await queue.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(ran);
    }
}
