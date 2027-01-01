using System.IO;
using Shortpad.Input.SharpHook;
using Xunit;

namespace Shortpad.Tests;

public sealed class SharpHookStartupTests
{
    [Fact]
    public async Task EnabledWithLiveSessionStarts()
    {
        var lifetime = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await HookStartup.WaitAsync(Task.CompletedTask, lifetime.Task, TimeSpan.FromSeconds(1));
        Assert.False(lifetime.Task.IsCompleted);
    }

    [Fact]
    public async Task StoppedOrFailedSessionDoesNotStart()
    {
        var enabled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            HookStartup.WaitAsync(enabled.Task, Task.CompletedTask, TimeSpan.FromSeconds(1)));
        await Assert.ThrowsAsync<IOException>(() =>
            HookStartup.WaitAsync(enabled.Task, Task.FromException(new IOException()), TimeSpan.FromSeconds(1)));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            HookStartup.WaitAsync(Task.CompletedTask, Task.CompletedTask, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task UnresponsiveSessionTimesOut()
    {
        var enabled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lifetime = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Assert.ThrowsAsync<TimeoutException>(() =>
            HookStartup.WaitAsync(enabled.Task, lifetime.Task, TimeSpan.Zero));
    }
}
