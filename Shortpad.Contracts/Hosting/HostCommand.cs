using System.Text.Json;

namespace Shortpad.Contracts.Hosting
{
    /// <summary>
    /// 请求 payload
    /// </summary>
    public sealed record HostCommand(
        string Action,
        JsonElement? Args = null
    );
}