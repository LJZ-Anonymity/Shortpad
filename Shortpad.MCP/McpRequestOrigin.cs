using System.Net;

namespace Shortpad.Mcp;

// Defaults to false outside an authenticated HTTP request. Forwarded headers are not trusted.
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
