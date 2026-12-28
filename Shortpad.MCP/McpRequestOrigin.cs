using System.Net;

namespace Shortpad.Mcp;

// 非认证 HTTP 请求中默认为 false；不信任转发头。
public static class McpRequestOrigin
{
    private static readonly AsyncLocal<bool> Local = new();
    public static bool IsLoopback => Local.Value;

    internal static IDisposable Enter(IPAddress? address)
    {
        bool previous = Local.Value;
        Local.Value = address is not null && IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);
        return new Scope(() => Local.Value = previous);
    }

    private sealed class Scope(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
