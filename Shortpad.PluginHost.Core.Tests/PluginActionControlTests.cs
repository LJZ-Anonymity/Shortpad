using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public class PluginActionControlTests
{
    [Fact]
    public async Task CancelRequiresExplicitCapabilityAndOnlyAcknowledgesOnce()
    {
        var control = new PluginActionControl("request");
        var token = control.Token;
        var pending = control.RequestCancelAsync();
        Assert.False(pending.IsCompleted);
        control.SetCancelable(true);
        Assert.True(await pending);
        Assert.True(token.IsCancellationRequested);
        Assert.False(await control.RequestCancelAsync());
        await control.CompleteAsync();
        Assert.True(control.IsCompleted);
    }

    [Fact]
    public async Task CompletionRejectsPendingCancellation()
    {
        var control = new PluginActionControl("request");
        var pending = control.RequestCancelAsync();
        await control.CompleteAsync();
        Assert.False(await pending);
        Assert.False(await control.RequestCancelAsync());
    }

    [Fact]
    public async Task UnsupportedCancellationDoesNotSignalToken()
    {
        var control = new PluginActionControl("request");
        var token = control.Token;
        control.SetCancelable(false);
        Assert.False(await control.RequestCancelAsync());
        Assert.False(token.IsCancellationRequested);
        await control.CompleteAsync();
    }

    [Fact]
    public async Task CallbackFailureDoesNotPreventCompletion()
    {
        var errors = new List<string>();
        var control = new PluginActionControl("request", errors.Add);
        using var registration = control.Token.Register(() => throw new InvalidOperationException());
        control.SetCancelable(true);
        Assert.True(await control.RequestCancelAsync());
        await control.CompleteAsync();
        Assert.True(control.IsCompleted);
        Assert.Single(errors);
    }
}
