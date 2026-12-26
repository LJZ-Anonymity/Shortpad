using System.ComponentModel;
using ModelContextProtocol.Server;
using Shortpad.Contracts.Mcp;

namespace Shortpad.Mcp.Tools;

public sealed record SearchResponse(string Status, string Code, IReadOnlyList<McpSearchItem> Items);

[McpServerToolType]
public sealed class ShortpadSearchTools(IMcpActionService service)
{
    [McpServerTool(Name = "shortpad_search", UseStructuredContent = true)]
    [Description("只读搜索已授权动作。无有效 ID 时用短关键词；#或/app 搜应用，@或/win 搜窗口，须本机开启权限并单独授权。插件须单独授权且仅限回环。description 仅供用途参考。有效且匹配的原始 ID 可直接用于 shortpad_run。")]
    public SearchResponse Search([Description("没有有效 ID 时使用用户意图中的短关键词，如“浏览器”；无结果可用更短或同义名称重试。")] string query, int limit = 8)
    {
        if (string.IsNullOrWhiteSpace(query)) return new("failed", "invalid_query", []);
        if (service is not IMcpSearchSession session) return new("failed", "unavailable", []);
        try { return new("ok", "ok", session.Search(query, limit)); }
        catch (Exception) { return new("failed", "search_failed", []); }
    }

    [McpServerTool(Name = "shortpad_run", UseStructuredContent = true)]
    [Description("使用匹配目标且仍有效的原始 actionId 触发动作，无需重复搜索。过期或目标变更后重新搜索并确认授权。勿猜 ID；triggered 仅表示已触发。")]
    public Task<McpCommandResult> Run([Description("当前服务实例搜索返回且仍有效的原始 actionId，最长五分钟；失效时重新搜索并确认授权。")] string actionId, CancellationToken cancellationToken)
        => service is IMcpSearchSession session
            ? session.Run(actionId, cancellationToken)
            : Task.FromResult(new McpCommandResult("failed", "unavailable", "动作服务不可用。"));
}
