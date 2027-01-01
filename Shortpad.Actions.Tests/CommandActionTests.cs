using Shortpad.Actions;
using Shortpad.Contracts.Models;
using Shortpad.Platform.Launching;
using Xunit;

namespace Shortpad.Actions.Tests;

public class CommandActionTests
{
    private sealed class Launcher : ITerminalLauncher
    {
        public string? Command { get; private set; }
        public bool Admin { get; private set; }
        public CancellationToken Token { get; private set; }

        public Task StartAsync(string command, bool runAsAdmin, CancellationToken cancellationToken = default)
        {
            Command = command;
            Admin = runAsAdmin;
            Token = cancellationToken;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task PassesCommandOptionsAndCancellationToLauncher()
    {
        var launcher = new Launcher();
        using var source = new CancellationTokenSource();
        await new CommandAction(launcher).RunAsync(new ButtonData { Location = "echo hello", Data1 = "True" }, source.Token);
        Assert.Equal("echo hello", launcher.Command);
        Assert.True(launcher.Admin);
        Assert.Equal(source.Token, launcher.Token);
    }

    [Fact]
    public void DoesNotLaunchInvalidOrCancelledCommands()
    {
        var launcher = new Launcher();
        var action = new CommandAction(launcher);
        Assert.Throws<ArgumentException>(() => { _ = action.RunAsync(new ButtonData { Location = "a\nb" }); });
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.Throws<OperationCanceledException>(() => { _ = action.RunAsync(new ButtonData { Location = "echo hello" }, source.Token); });
        Assert.Null(launcher.Command);
    }
}
