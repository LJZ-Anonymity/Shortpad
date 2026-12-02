using System.Text.Json.Serialization;
using ModelContextProtocol.Server;
using Shortpad.Contracts.Models;
using Shortpad.Contracts.Mcp;
using System.ComponentModel;
using System.Text.Json;

namespace Shortpad.Mcp.Tools
{
    [McpServerToolType]
    [Description("Shortpad 动作工具组：先用 shortpad_search_action 搜索，再用 shortpad_run_action 执行。")]
    public sealed class ShortpadActionTools(IMcpActionService service)
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };

        [McpServerTool(Name = "shortpad_search_action")]
        [Description("按名称关键词搜索 Shortpad 中已配置的动作，返回候选列表（每项含 buttonId、name、tableName、actionType）。" +
            "只做查询，不会执行任何动作，也无需征求用户确认，可以直接调用。" +
            "如果没有结果，请换更短或相近的关键词重试。" +
            "拿到结果后，把目标动作的 buttonId 和 tableName 原样传给 shortpad_run_action。")]
        public string SearchAction(
            [Description("动作名称中的关键词，例如 \"GitHub\"。建议使用名称里的核心词，不区分大小写。")] string keyword)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(keyword))
                {
                    return ToJson(new
                    {
                        success = false,
                        message = "关键词不能为空。",
                        items = Array.Empty<ActionInfo>()
                    });
                }

                // 如果项目里有 McpLogger.Info，可替换成 McpLogger.Info(...)
                Console.WriteLine($"[shortpad_search_action] keyword=\"{keyword}\"");

                var items = service.SearchByName(keyword);

                Console.WriteLine($"[shortpad_search_action] keyword=\"{keyword}\" count={items.Count}");

                return ToJson(new
                {
                    success = true,
                    count = items.Count,
                    message = items.Count == 0
                        ? "未找到匹配的动作。请换一个更短或相近的关键词重新搜索，不要向用户索要 buttonId 或 tableName。"
                        : $"共找到 {items.Count} 个候选动作。请选择最匹配的一项，把它的 buttonId 和 tableName 传给 shortpad_run_action。",
                    items
                });
            }
            catch (Exception ex)
            {
                McpLogger.Error("SearchAction 发生异常", ex);
                return ToJson(new
                {
                    success = false,
                    message = $"搜索动作时发生错误：{ex.Message}",
                    items = Array.Empty<ActionInfo>()
                });
            }
        }

        [McpServerTool(Name = "shortpad_run_action")]
        [Description("执行一个 Shortpad 动作（打开文件、网站、应用或 URI 协议）。" +
            "buttonId 和 tableName 必须来自 shortpad_search_action 的返回结果，两者需要同时提供。" +
            "返回 success 为 true 表示动作已实际触发；为 false 时，message 里是失败原因。")]
        public async Task<string> RunAction(
            [Description("搜索结果中目标动作的 buttonId，原样使用。")] int buttonId,
            [Description("搜索结果中目标动作的 tableName（例如 \"_global\"），原样使用。")] string tableName)
        {
            if (buttonId <= 0)
            {
                McpLogger.Error("RunAction: 无效的动作 ID，必须为大于 0 的整数。");
                return FormatRunResult(false, null, tableName, "无效的动作 ID，必须为大于 0 的整数。");
            }

            if (string.IsNullOrWhiteSpace(tableName))
            {
                McpLogger.Error("RunAction: 表名不能为空，请先通过 shortpad_search_action 获取 tableName。");
                return FormatRunResult(false, null, tableName, "表名不能为空，请先通过 shortpad_search_action 获取 tableName。");
            }

            ActionInfo? action = null;
            try
            {
                action = service.GetById(buttonId, tableName);
                if (action is null)
                {
                    McpLogger.Error($"RunAction: 未找到表 '{tableName}' 中 ID 为 {buttonId} 的动作。");
                    return FormatRunResult(false, null, tableName, $"未找到表 '{tableName}' 中 ID 为 {buttonId} 的动作。");
                }

                if (IsBlockedActionType(action.ActionType))
                {
                    McpLogger.Error($"RunAction: 动作类型 '{action.ActionType}' 不允许通过 MCP 执行。");
                    return FormatRunResult(
                        false,
                        action.Name,
                        action.TableName,
                        $"动作类型 '{action.ActionType}' 不允许通过 MCP 执行。");
                }

                var result = await service.RunAsync(buttonId, tableName);
                return FormatRunResult(result.Success, action.Name, action.TableName, result.Message);
            }
            catch (OperationCanceledException)
            {
                McpLogger.Error($"RunAction: 请求在等待期间已取消。");
                return FormatRunResult(false, action?.Name, tableName, "请求在等待期间已取消。");
            }
            catch (Exception ex)
            {
                McpLogger.Error($"RunAction: 执行动作时发生错误：{ex.Message}", ex);
                return FormatRunResult(false, action?.Name, tableName, $"执行动作时发生错误：{ex.Message}");
            }
        }

        /// <summary>
        /// 被禁止的动作类型
        /// </summary>
        /// <param name="actionType"></param>
        /// <returns></returns>
        private static bool IsBlockedActionType(ActionType actionType) => actionType switch
        {
            ActionType.OpenFile or
            ActionType.OpenWebsite or
            ActionType.OpenFiles or
            ActionType.OpenUwpApp or
            ActionType.OpenUri => false,

            ActionType.LoadExtension or
            ActionType.OpenActionPage => true,

            _ => true
        };

        private static string FormatRunResult(bool success, string? actionName, string? tableName, string message)
        {
            return ToJson(new
            {
                success,
                actionName = actionName ?? string.Empty,
                tableName = tableName ?? string.Empty,
                message
            });
        }

        private static string ToJson(object payload)
        {
            return JsonSerializer.Serialize(payload, JsonOptions);
        }
    }
}