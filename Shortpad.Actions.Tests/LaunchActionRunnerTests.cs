using Shortpad.Actions;
using Shortpad.Contracts.Launching;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Actions.Tests;

public sealed class LaunchActionRunnerTests
{
    private sealed class Launcher(Func<LaunchRequest, LaunchResult> respond) : IActionLauncher
    {
        public List<LaunchRequest> Requests { get; } = [];

        public Task<LaunchResult> LaunchAsync(LaunchRequest request, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static ButtonData Files() => new()
    {
        ActionType = ActionType.OpenFile,
        Location = FileTargets.Encode([new("one", "--a", "work"), new("two"), new("three")])
    };

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 1)]
    public async Task RespectsFailurePolicyAndPreservesTargetOptions(bool continueOnFailure, int count)
    {
        var launcher = new Launcher(r => r.Location == "one" ? LaunchResult.Fail("failed") : LaunchResult.Ok());
        var result = await new LaunchActionRunner(launcher).RunAsync(Files(), true, continueOnFailure);
        Assert.False(result.Success);
        Assert.Equal("failed", result.ErrorMessage);
        Assert.Equal(count, launcher.Requests.Count);
        Assert.Equal("--a", launcher.Requests[0].Arguments);
        Assert.Equal("work", launcher.Requests[0].WorkingDirectory);
        Assert.True(launcher.Requests[0].LiteralLocation);
    }

    [Fact]
    public async Task MapsSingleRequestAndRejectsUnsupportedActions()
    {
        var launcher = new Launcher(_ => LaunchResult.Ok());
        var runner = new LaunchActionRunner(launcher);
        Assert.True((await runner.RunAsync(new() { ActionType = ActionType.OpenWebsite, Location = "https://example.com" }, false, false)).Success);
        Assert.Equal(LaunchKind.OpenWebsite, Assert.Single(launcher.Requests).Kind);
        Assert.False((await runner.RunAsync(new() { ActionType = ActionType.LoadPlugin }, false, false)).Success);
        Assert.Single(launcher.Requests);
    }

    [Fact]
    public async Task CancellationPreventsDispatch()
    {
        var launcher = new Launcher(_ => LaunchResult.Ok());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LaunchActionRunner(launcher)
            .RunAsync(Files(), false, true, new CancellationToken(true)));
        Assert.Empty(launcher.Requests);
    }
}
