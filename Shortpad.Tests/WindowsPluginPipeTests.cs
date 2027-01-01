using System.IO;
using Shortpad.Platform.Windows;
using Xunit;

namespace Shortpad.Tests;

public sealed class WindowsPluginPipeTests
{
    [Fact]
    public async Task ServerIdentity_MustMatchConnectedProcess()
    {
        string name = "shortpad-test-" + Guid.NewGuid().ToString("N");
        using var server = WindowsPluginPipe.CreateServer(name);
        using var client = WindowsPluginPipe.CreateClient(name);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        Task waiting = server.WaitForConnectionAsync(timeout.Token);
        await client.ConnectAsync(timeout.Token);
        await waiting;

        WindowsPluginPipe.VerifyServerProcess(client, Environment.ProcessId);
        Assert.Throws<IOException>(() => WindowsPluginPipe.VerifyServerProcess(client, -1));
    }
}
