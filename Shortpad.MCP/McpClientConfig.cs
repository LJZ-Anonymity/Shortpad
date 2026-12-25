using System.Text.Json;

namespace Shortpad.Mcp;

public static class McpClientConfig
{
    public static string Generate(string client, int port, string? token, bool includeSecret = false)
    {
        if (port is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        string url = $"http://127.0.0.1:{port}/mcp";
        bool hasToken = !string.IsNullOrWhiteSpace(token);
        string value = includeSecret ? token!.Trim() : "<YOUR_TOKEN>";
        if (client == "Codex")
        {
            string config = $"[mcp_servers.shortpad]\nurl = {JsonSerializer.Serialize(url)}";
            return hasToken ? config + $"\nhttp_headers = {{ Authorization = {JsonSerializer.Serialize("Bearer " + value)} }}" : config;
        }
        if (client is not ("Cursor" or "Claude Code" or "任意 MCP 客户端")) throw new ArgumentException("未知客户端。", nameof(client));
        var server = new Dictionary<string, object> { ["url"] = url };
        if (client is "Claude Code" or "任意 MCP 客户端") server["type"] = "http";
        if (hasToken) server["headers"] = new Dictionary<string, string> { ["Authorization"] = "Bearer " + value };
        return JsonSerializer.Serialize(new { mcpServers = new Dictionary<string, object> { ["shortpad"] = server } },
            new JsonSerializerOptions { WriteIndented = true });
    }

    public static string ClaudeCommand(int port, bool hasToken)
    {
        if (port is < 1024 or > 65535) return string.Empty;
        return $"claude mcp add --transport http --scope user shortpad http://127.0.0.1:{port}/mcp" +
            (hasToken ? " --header \"Authorization: Bearer <YOUR_TOKEN>\"" : "");
    }

    public static string CodexCommand(int port, bool hasToken)
    {
        if (port is < 1024 or > 65535) return string.Empty;
        return $"codex mcp add shortpad --url http://127.0.0.1:{port}/mcp" +
            (hasToken ? " --bearer-token-env-var SHORTPAD_MCP_TOKEN" : "");
    }
}
