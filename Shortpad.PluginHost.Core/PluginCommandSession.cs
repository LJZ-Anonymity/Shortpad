using System.Text.Json;
using System.Threading.Channels;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;

namespace Shortpad.PluginHost.Core;

public static class PluginCommandSession
{
    public static async Task RunAsync(
        HostEnvelopeConnection connection,
        Func<HostEnvelope, PluginActionControl?, Task<HostResult>> dispatch,
        Action<ChannelWriter<HostEnvelope>> connected,
        Func<Task> stopping,
        Action<string>? log = null)
    {
        var outbox = Channel.CreateUnbounded<HostEnvelope>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

        Task writerTask = Task.Run(async () =>
        {
            try
            {
                await foreach (var envelope in outbox.Reader.ReadAllAsync().ConfigureAwait(false))
                {
                    try { await connection.WriteAsync(envelope).ConfigureAwait(false); }
                    catch { break; }
                }
            }
            catch { }
        });

        PluginActionControl? activeAction = null;
        Task? activeActionTask = null;

        async Task<HostResult> DispatchAsync(HostEnvelope request, PluginActionControl? control = null)
        {
            try { return await dispatch(request, control).ConfigureAwait(false); }
            catch (Exception ex)
            {
                log?.Invoke($"[派发失败] Type={request.Type}: {ex}");
                return new HostResult(false, request.Type == "plugin-action" ? "插件动作执行失败。" : ex.ToString(),
                    HostProtocol.ErrorUnknownCommand);
            }
        }

        async Task DispatchActionAsync(HostEnvelope request, PluginActionControl control)
        {
            HostResult result;
            try { result = await DispatchAsync(request, control).ConfigureAwait(false); }
            finally { await control.CompleteAsync().ConfigureAwait(false); }
            outbox.Writer.TryWrite(Response(request.RequestId, result));
        }

        async Task SendCancelResponseAsync(HostEnvelope request, PluginActionControl control)
        {
            bool accepted = await control.RequestCancelAsync().ConfigureAwait(false);
            outbox.Writer.TryWrite(Response(request.RequestId, accepted
                ? new HostResult(true)
                : new HostResult(false, "动作不可取消、已结束或已请求取消。", HostProtocol.ErrorCancelUnavailable)));
        }

        try
        {
            connected(outbox.Writer);
            while (true)
            {
                string? line;
                try { line = await connection.ReadLineAsync().ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    log?.Invoke("读取管道时连接断开。");
                    break;
                }
                if (line is null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                HostEnvelope? envelope = null;
                try { envelope = HostEnvelopeConnection.Decode(line); }
                catch (JsonException ex) { log?.Invoke($"[反序列化失败] {ex.Message}"); }

                if (envelope is null)
                {
                    outbox.Writer.TryWrite(Response(ExtractRequestId(line) ?? string.Empty,
                        new HostResult(false, "invalid envelope", HostProtocol.ErrorInvalidEnvelope)));
                    continue;
                }
                if (envelope.Kind != MessageKind.Request)
                {
                    log?.Invoke($"[忽略] 非 Request 消息: Kind={envelope.Kind}");
                    continue;
                }

                log?.Invoke($"收到命令: Type={envelope.Type}, RequestId={envelope.RequestId}");
                // 执行期间仅允许取消请求，其余命令返回忙碌。
                if (activeAction is { IsCompleted: false } running)
                {
                    if (envelope.RequestId == running.RequestId) continue;
                    if (envelope.Type == "cancel-operation")
                    {
                        string? target = envelope.Payload is { ValueKind: JsonValueKind.String } payload ? payload.GetString() : null;
                        if (target == running.RequestId) _ = SendCancelResponseAsync(envelope, running);
                        else outbox.Writer.TryWrite(Response(envelope.RequestId,
                            new HostResult(false, "取消目标不存在。", HostProtocol.ErrorCancelUnavailable)));
                    }
                    else outbox.Writer.TryWrite(Response(envelope.RequestId,
                        new HostResult(false, "插件动作执行中。", HostProtocol.ErrorBusy)));
                    continue;
                }
                if (envelope.Type == "cancel-operation")
                {
                    outbox.Writer.TryWrite(Response(envelope.RequestId,
                        new HostResult(false, "取消目标不存在。", HostProtocol.ErrorCancelUnavailable)));
                    continue;
                }
                if (envelope.Type == "plugin-action")
                {
                    activeAction = new PluginActionControl(envelope.RequestId, log);
                    activeActionTask = DispatchActionAsync(envelope, activeAction);
                    continue;
                }

                var result = await DispatchAsync(envelope).ConfigureAwait(false);
                outbox.Writer.TryWrite(Response(envelope.RequestId, result));
                if (envelope.Type == "shutdown") break;
            }
        }
        finally
        {
            if (activeActionTask is not null)
                try { await activeActionTask.ConfigureAwait(false); } catch (Exception ex) { log?.Invoke(ex.Message); }
            try { await stopping().ConfigureAwait(false); }
            catch (Exception ex) { log?.Invoke($"[插件清理失败] {ex.Message}"); }
            outbox.Writer.TryComplete();
            try { await writerTask.ConfigureAwait(false); } catch { }
        }
    }

    private static HostEnvelope Response(string requestId, HostResult result) =>
        new(requestId, MessageKind.Response, "result", JsonSerializer.SerializeToElement(result));

    private static string? ExtractRequestId(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (doc.RootElement.TryGetProperty("RequestId", out var id) && id.ValueKind == JsonValueKind.String)
                return id.GetString();
            if (doc.RootElement.TryGetProperty("requestId", out id) && id.ValueKind == JsonValueKind.String)
                return id.GetString();
        }
        catch (JsonException) { }
        return null;
    }
}
