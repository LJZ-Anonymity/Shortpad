using System.Text;
using System.Text.Json;

namespace Shortpad.Contracts.Hosting;

// UTF-8 无 BOM 的逐行 JSON 协议。调用方负责串行写入及底层传输的生命周期。
public sealed class HostEnvelopeConnection : IDisposable
{
    private readonly StreamReader reader;
    private readonly StreamWriter writer;

    public HostEnvelopeConnection(Stream stream)
    {
        reader = new StreamReader(stream, Encoding.UTF8, false, 1024, leaveOpen: true);
        writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };
    }

    public Task<string?> ReadLineAsync() => reader.ReadLineAsync();

    public static HostEnvelope? Decode(string line) => JsonSerializer.Deserialize<HostEnvelope>(line);

    public void Write(HostEnvelope envelope) => writer.WriteLine(JsonSerializer.Serialize(envelope));

    public Task WriteAsync(HostEnvelope envelope) => writer.WriteLineAsync(JsonSerializer.Serialize(envelope));

    public void Dispose()
    {
        try { writer.Dispose(); }
        finally { reader.Dispose(); }
    }
}
