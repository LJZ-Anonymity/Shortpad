using Shortpad.Input;
using Xunit;

namespace Shortpad.Input.Tests;

public sealed class OrderedInputQueueTests
{
    [Fact]
    public void PauseInvalidatesOldWorkEvenAfterResume()
    {
        var gate = new InputInteractionGate();
        long pending = gate.Capture();
        Assert.True(gate.IsCurrent(pending, false));
        gate.Invalidate();
        Assert.False(gate.IsCurrent(pending, true));
        Assert.False(gate.IsCurrent(pending, false));
        Assert.False(gate.IsCurrent(gate.Capture(), true));
        Assert.True(gate.IsCurrent(gate.Capture(), false));
    }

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
