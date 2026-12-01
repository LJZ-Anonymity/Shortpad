using Shortpad.Contracts.Models;

namespace Shortpad.Contracts.Hosting
{
    /// <summary>toast 事件 payload（Event 类型 + "toast"）</summary>
    public sealed record ToastEvent(string Message, ToastType Type);
}