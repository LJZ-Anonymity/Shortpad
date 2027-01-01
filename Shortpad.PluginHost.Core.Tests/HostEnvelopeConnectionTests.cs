using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public class HostEnvelopeConnectionTests
{
    [Fact]
    public async Task WritesExistingUtf8LineFormatAndReadsItBack()
    {
        using var stream = new MemoryStream();
        using var connection = new HostEnvelopeConnection(stream);
        var envelope = new HostEnvelope("abc", MessageKind.Request, "test",
            JsonSerializer.SerializeToElement("中文\n第二行"));
        connection.Write(envelope);
        var bytes = stream.ToArray();
        Assert.Equal(JsonSerializer.Serialize(envelope) + Environment.NewLine, Encoding.UTF8.GetString(bytes));
        Assert.False(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        stream.Position = 0;
        var line = await connection.ReadLineAsync();
        var decoded = HostEnvelopeConnection.Decode(line!);
        Assert.Equal(envelope.RequestId, decoded!.RequestId);
        Assert.Equal("中文\n第二行", decoded.Payload!.Value.GetString());
        Assert.Null(await connection.ReadLineAsync());
        Assert.Throws<JsonException>(() => HostEnvelopeConnection.Decode("{"));
    }

    [Fact]
    public async Task DuplexPipeCarriesRequestAndResponse()
    {
        string name = "shortpad-test-" + Guid.NewGuid().ToString("N");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        var wait = server.WaitForConnectionAsync(timeout.Token);
        await client.ConnectAsync(timeout.Token);
        await wait;
        using var sender = new HostEnvelopeConnection(client);
        using var receiver = new HostEnvelopeConnection(server);
        var requestLine = receiver.ReadLineAsync();
        await sender.WriteAsync(new HostEnvelope("id", MessageKind.Request, "handshake")).WaitAsync(timeout.Token);
        var request = HostEnvelopeConnection.Decode((await requestLine.WaitAsync(timeout.Token))!);
        Assert.Equal(MessageKind.Request, request!.Kind);
        var responseLine = sender.ReadLineAsync();
        await receiver.WriteAsync(new HostEnvelope(request.RequestId, MessageKind.Response, "result")).WaitAsync(timeout.Token);
        var response = HostEnvelopeConnection.Decode((await responseLine.WaitAsync(timeout.Token))!);
        Assert.Equal(request.RequestId, response!.RequestId);
        Assert.Equal(MessageKind.Response, response.Kind);
    }
}

