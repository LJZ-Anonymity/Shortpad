using System.Net;
using Microsoft.AspNetCore.Http;

namespace Shortpad.Mcp;

internal static class McpTransportSecurity
{
    internal static bool IsTrustedRequest(HttpRequest request, bool allowLan)
    {
        string host;
        int port;
        try
        {
            host = request.Host.Host.Trim('[', ']');
            port = request.Host.Port ?? 80;
        }
        catch (FormatException) { return false; }

        bool local = host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
        bool lanHost = allowLan && (IPAddress.TryParse(host, out _) ||
            host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase));
        if ((!local && !lanHost) || port is < 1 or > 65535 ||
            request.HttpContext.Connection.LocalPort is > 0 and var localPort && port != localPort)
            return false;

        if (!request.Headers.TryGetValue("Origin", out var origins)) return true;
        if (origins.Count != 1 || !Uri.TryCreate(origins[0], UriKind.Absolute, out var origin)) return false;
        return origin.Scheme == "http" && origin.UserInfo.Length == 0 && origin.AbsolutePath == "/" &&
            origin.Query.Length == 0 && origin.Fragment.Length == 0 && origin.Port == port &&
            origin.Host.Trim('[', ']').Equals(host, StringComparison.OrdinalIgnoreCase);
    }
}
