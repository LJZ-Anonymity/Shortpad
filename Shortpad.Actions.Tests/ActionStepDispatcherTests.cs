using Shortpad.Contracts.Launching;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Actions.Tests;

public sealed class ActionStepDispatcherTests
{
    private sealed class Launcher : IActionLauncher
    {
        public List<LaunchRequest> Requests { get; } = [];
        public Task<LaunchResult> LaunchAsync(LaunchRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(LaunchResult.Ok());
        }
    }

    [Theory]
    [InlineData(ActionType.ExecuteCommand, "command")]
    [InlineData(ActionType.TextSnippet, "text")]
    [InlineData(ActionType.LoadPlugin, "plugin")]
    [InlineData(ActionType.OpenActionPage, "page")]
    public async Task RoutesOnlyToSelectedAdapter(ActionType type, string expected)
    {
        var calls = new List<string>();
        var launcher = new Launcher();
        Task<bool> Record(string name) { calls.Add(name); return Task.FromResult(true); }
        var dispatcher = new ActionStepDispatcher(launcher, (_, _) => Record("command"),
            (_, _) => Record("text"), (_, _) => Record("plugin"), (_, _) => Record("page"));
        Assert.True(await dispatcher.DispatchAsync(new() { ActionType = type }, false, default));
        Assert.Equal(expected, Assert.Single(calls));
        Assert.Empty(launcher.Requests);
    }

    [Fact]
    public async Task LaunchesWithLiteralTargetsAndRejectsNestedDispatch()
    {
        var launcher = new Launcher();
        Task<bool> Unexpected(ButtonData _, CancellationToken ct) => throw new InvalidOperationException();
        var dispatcher = new ActionStepDispatcher(launcher, Unexpected, Unexpected, Unexpected, Unexpected);
        Assert.True(await dispatcher.DispatchAsync(new() { ActionType = ActionType.OpenFile, Location = "file.txt" }, true, default));
        Assert.True(Assert.Single(launcher.Requests).LiteralLocation);
        Assert.False(await dispatcher.DispatchAsync(new() { ActionType = ActionType.ActionSequence }, false, default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatcher.DispatchAsync(
            new() { ActionType = ActionType.OpenWebsite }, false, new CancellationToken(true)));
        Assert.Single(launcher.Requests);
    }
}
