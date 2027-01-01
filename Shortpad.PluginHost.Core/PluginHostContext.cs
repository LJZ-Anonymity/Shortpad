using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using Shortpad.Contracts.Plugins;

namespace Shortpad.PluginHost.Core;

public sealed class PluginHostContext(
    string pluginId, string dataDir,
    ConcurrentQueue<ToastEvent> pending) : IPluginHostContext
{
    private readonly Lock _outboxLock = new();
    private ChannelWriter<HostEnvelope>? _outboxWriter;

    public string PluginId { get; } = pluginId;
    public string DataDirectory { get; } = dataDir;
    public int HostApiVersion => HostProtocol.Version;

    public void AttachOutbox(ChannelWriter<HostEnvelope> writer)
    {
        lock (_outboxLock)
        {
            _outboxWriter = writer;
            while (pending.TryDequeue(out var toast))
                writer.TryWrite(new HostEnvelope(string.Empty, MessageKind.Event, "toast",
                    JsonSerializer.SerializeToElement(toast)));
        }
    }

    public void DetachOutbox()
    {
        lock (_outboxLock)
        {
            _outboxWriter = null;
        }
    }

    public void EnqueueOrSendToast(ToastEvent evt)
    {
        lock (_outboxLock)
        {
            if (_outboxWriter is null)
            {
                pending.Enqueue(evt);
            }
            else
            {
                _outboxWriter.TryWrite(new HostEnvelope(
                    string.Empty, MessageKind.Event, "toast",
                    JsonSerializer.SerializeToElement(evt)));
            }
        }
    }

    public void ShowToast(string message, ToastType type)
        => EnqueueOrSendToast(new ToastEvent(message, type));
}
