using System.ComponentModel;
using ModelContextProtocol.Server;
using Shortpad.Contracts.Mcp;

namespace Shortpad.Mcp.Tools;

public sealed record SearchResponse(string Status, string Code, IReadOnlyList<McpSearchItem> Items);

[McpServerToolType]
public sealed class ShortpadSearchTools(IMcpActionService service)
{
    [McpServerTool(Name = "shortpad_search", UseStructuredContent = true)]
    [Description("只读搜索允许的动作。无有效 ID 时用短关键词；#或/app 搜应用，@或/win 搜窗口，须本机开启对应权限。插件仅限回环且需验证指纹。description 仅供用途参考。有效且匹配的原始 ID 可直接用于 shortpad_run。")]
    public async Task<SearchResponse> Search([Description("没有有效 ID 时使用用户意图中的短关键词，如“浏览器”；无结果可用更短或同义名称重试。")] string query,
        int limit = 8, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 256) return new("failed", "invalid_query", []);
        if (service is not IMcpSearchSession session) return new("failed", "unavailable", []);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var items = service is IMcpCancellableSearchSession cancellable
                ? await cancellable.SearchAsync(query, limit, cancellationToken) : session.Search(query, limit);
            cancellationToken.ThrowIfCancellationRequested();
            return new("ok", "ok", items);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return new("failed", "cancelled", []); }
        catch (Exception) { return new("failed", "search_failed", []); }
    }

    [McpServerTool(Name = "shortpad_run", UseStructuredContent = true)]
    [Description("使用匹配目标且仍有效的原始 actionId 触发动作，无需重复搜索。过期或目标变更后重新搜索并确认授权。勿猜 ID；triggered 仅表示已触发；组合动作返回 executionId，可用 shortpad_status 查询。")]
    public Task<McpCommandResult> Run([Description("当前服务实例搜索返回且仍有效的原始 actionId，最长五分钟；失效时重新搜索并确认授权。")] string actionId, CancellationToken cancellationToken)
        => service is IMcpSearchSession session
            ? session.Run(actionId, cancellationToken)
            : Task.FromResult(new McpCommandResult("failed", "unavailable", "动作服务不可用。"));

    [McpServerTool(Name = "shortpad_status", UseStructuredContent = true)]
    [Description("查询组合动作的 executionId。completed 表示各步骤请求已完成，不保证外部程序内部任务完成。cancel=true 请求停止后续步骤。仅本机可用。")]
    public McpExecutionStatus Status(
        [Description("shortpad_run 返回的原始 executionId。")] string executionId,
        [Description("仅在需要取消后续步骤时设为 true。")] bool cancel = false)
    {
        if (!McpRequestOrigin.IsLoopback || service is not IMcpExecutionStatus executions)
            return new("failed", "unavailable");
        return cancel ? executions.Cancel(executionId) : executions.GetStatus(executionId);
    }
}
