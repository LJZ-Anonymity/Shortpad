using System.IO.Pipes;
using Shortpad.Platform.Plugins;
using Xunit;

namespace Shortpad.Platform.Tests;

public sealed class PluginHostPipeConnectorTests
{
    private static string Name() => "sp-test-" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task VerifiesPeerBeforeReturningConnection()
    {
        string name = Name();
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        Task accepting = server.WaitForConnectionAsync();
        bool verified = false;
        using var client = await PluginHostPipeConnector.ConnectAsync(
            () => new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous),
            pipe => { Assert.True(pipe.IsConnected); verified = true; }, () => false, TimeSpan.FromSeconds(5));
        await accepting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(verified);
    }

    [Fact]
    public async Task RejectsAndDisposesUnverifiedConnection()
    {
        string name = Name();
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        Task accepting = server.WaitForConnectionAsync();
        var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Assert.ThrowsAsync<IOException>(() => PluginHostPipeConnector.ConnectAsync(
            () => client, _ => throw new IOException("身份不匹配"), () => false, TimeSpan.FromSeconds(5)));
        await accepting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Throws<ObjectDisposedException>(() => client.Connect(0));
    }

    [Fact]
    public async Task DoesNotConnectAfterHostExit()
    {
        var client = new NamedPipeClientStream(".", Name(), PipeDirection.InOut, PipeOptions.Asynchronous);
        bool verified = false;
        await Assert.ThrowsAsync<IOException>(() => PluginHostPipeConnector.ConnectAsync(
            () => client, _ => verified = true, () => true, TimeSpan.FromSeconds(5)));
        Assert.False(verified);
        Assert.Throws<ObjectDisposedException>(() => client.Connect(0));
    }

    [Fact]
    public async Task TimesOutWhenHostNeverConnects()
    {
        var client = new NamedPipeClientStream(".", Name(), PipeDirection.InOut, PipeOptions.Asynchronous);
        await Assert.ThrowsAsync<TimeoutException>(() => PluginHostPipeConnector.ConnectAsync(
            () => client, _ => throw new InvalidOperationException(), () => false, TimeSpan.FromMilliseconds(250)));
        Assert.Throws<ObjectDisposedException>(() => client.Connect(0));
    }
}
