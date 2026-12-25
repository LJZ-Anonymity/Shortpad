using System.ComponentModel;
using ModelContextProtocol.Server;
using Shortpad.Contracts.Mcp;

namespace Shortpad.Mcp.Tools;

public sealed record SearchResponse(string Status, string Code, IReadOnlyList<McpSearchItem> Items);

[McpServerToolType]
public sealed class ShortpadSearchTools(IMcpActionService service)
{
    [McpServerTool(Name = "shortpad_search", UseStructuredContent = true)]
    [Description("搜索允许执行的 Shortpad 动作。选定结果后使用 shortpad_run。")]
    public SearchResponse Search(string query, int limit = 8)
    {
        if (string.IsNullOrWhiteSpace(query)) return new("failed", "invalid_query", []);
        if (service is not IMcpSearchSession session) return new("failed", "unavailable", []);
        try { return new("ok", "ok", session.Search(query, limit)); }
        catch (Exception) { return new("failed", "search_failed", []); }
    }

    [McpServerTool(Name = "shortpad_run", UseStructuredContent = true)]
    [Description("触发搜索结果中的动作。使用原样 actionId。")]
    public Task<McpCommandResult> Run(string actionId, CancellationToken cancellationToken)
        => service is IMcpSearchSession session
            ? session.Run(actionId, cancellationToken)
            : Task.FromResult(new McpCommandResult("failed", "unavailable", "动作服务不可用。"));
}
