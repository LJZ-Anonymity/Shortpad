using Shortpad.Services.Actions;
using Shortpad.Services.Mcp;
using Xunit;

namespace Shortpad.Tests;

public sealed class SequenceExecutionRegistryTests
{
    [Fact]
    public async Task ReportsProgressAndCompletion()
    {
        var registry = new SequenceExecutionRegistry();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = registry.Start(async (report, token) =>
        {
            report(new(1, "测试", SequenceStepState.Started));
            report(new(1, "测试", SequenceStepState.Dispatched));
            started.SetResult();
            await release.Task.WaitAsync(token);
            return true;
        });
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, registry.GetStatus(result.ExecutionId).Dispatched);
        release.SetResult();
        await WaitForTerminal(registry, result.ExecutionId!);
        Assert.Equal("completed", registry.GetStatus(result.ExecutionId).Status);
    }

    [Fact]
    public async Task CancellationAndFailureAreDistinct()
    {
        var registry = new SequenceExecutionRegistry();
        var result = registry.Start(async (_, token) => { await Task.Delay(Timeout.Infinite, token); return true; });
        Assert.Equal("cancelling", registry.Cancel(result.ExecutionId).Status);
        await WaitForTerminal(registry, result.ExecutionId!);
        Assert.Equal("cancelled", registry.GetStatus(result.ExecutionId).Status);
        var failure = registry.Start((_, _) => Task.FromResult(false));
        await WaitForTerminal(registry, failure.ExecutionId!);
        Assert.Equal("failed", registry.GetStatus(failure.ExecutionId).Status);
        Assert.Equal("invalid_execution_id", registry.GetStatus("invalid").Code);
    }

    private static async Task WaitForTerminal(SequenceExecutionRegistry registry, string id)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (registry.GetStatus(id).Status is "running" or "cancelling")
            await Task.Delay(10, timeout.Token);
    }
}
