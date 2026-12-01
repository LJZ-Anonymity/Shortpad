using Shortpad.Contracts.Models;
using System.Text.Json;

namespace Shortpad.Contracts.Hosting
{
    /// <summary>
    /// 统一信封：所有 IPC 消息（请求/响应/事件）都使用它。
    /// Kind 决定语义，Type 决定具体命令名或事件名，Payload 为具体内容。
    /// </summary>
    public sealed record HostEnvelope(
        string RequestId,
        MessageKind Kind,
        string Type,
        JsonElement? Payload = null
    );

    /// <summary>请求 payload（原 HostCommand，不再包含 ToastType）</summary>
    public sealed record HostCommand(
        string Action,
        JsonElement? Args = null
    );

    /// <summary>toast 事件 payload（Event 类型 + "toast"）</summary>
    public sealed record ToastEvent(string Message, ToastType Type);

    /// <summary>版本握手请求 payload</summary>
    public sealed record HandshakeRequest(int ClientVersion);
}