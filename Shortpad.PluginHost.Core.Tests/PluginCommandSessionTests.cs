using System.IO.Pipes;
using System.Text.Json;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public class PluginCommandSessionTests
{
    [Fact]
    public async Task BusyCancellationAndShutdownUseTheSameSession()
    {
        string name = "shortpad-session-test-" + Guid.NewGuid().ToString("N");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var waiting = server.WaitForConnectionAsync(timeout.Token);
        await client.ConnectAsync(timeout.Token);
        await waiting;
        using var host = new HostEnvelopeConnection(server);
        using var caller = new HostEnvelopeConnection(client);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool stopped = false;
        async Task<HostResult> Dispatch(HostEnvelope request, PluginActionControl? control)
        {
            if (request.Type != "plugin-action") return new(true);
            control!.SetCancelable(true);
            started.SetResult();
            try { await Task.Delay(Timeout.Infinite, control.Token); }
            catch (OperationCanceledException) when (control.Token.IsCancellationRequested) { }
            return new(false);
        }
        var session = PluginCommandSession.RunAsync(host, Dispatch, _ => { }, () =>
        {
            stopped = true;
            return Task.CompletedTask;
        });
        async Task<HostEnvelope> Read() =>
            HostEnvelopeConnection.Decode((await caller.ReadLineAsync().WaitAsync(timeout.Token))!)!;
        static HostEnvelope Request(string id, string type, string? target = null) =>
            new(id, MessageKind.Request, type, target is null ? null : JsonSerializer.SerializeToElement(target));
        static HostResult Result(HostEnvelope e) => e.Payload!.Value.Deserialize<HostResult>()!;

        await caller.WriteAsync(Request("action", "plugin-action")).WaitAsync(timeout.Token);
        await started.Task.WaitAsync(timeout.Token);
        await caller.WriteAsync(Request("busy", "metadata")).WaitAsync(timeout.Token);
        var busy = await Read();
        Assert.Equal("busy", busy.RequestId);
        Assert.Equal(HostProtocol.ErrorBusy, Result(busy).ErrorCode);
        await caller.WriteAsync(Request("wrong", "cancel-operation", "missing")).WaitAsync(timeout.Token);
        Assert.Equal(HostProtocol.ErrorCancelUnavailable, Result(await Read()).ErrorCode);
        await caller.WriteAsync(Request("cancel", "cancel-operation", "action")).WaitAsync(timeout.Token);
        var responses = new[] { await Read(), await Read() }.ToDictionary(e => e.RequestId);
        Assert.True(Result(responses["cancel"]).Ok);
        Assert.False(Result(responses["action"]).Ok);
        await caller.WriteAsync(Request("end", "shutdown")).WaitAsync(timeout.Token);
        Assert.True(Result(await Read()).Ok);
        await session.WaitAsync(timeout.Token);
        Assert.True(stopped);
    }
}
