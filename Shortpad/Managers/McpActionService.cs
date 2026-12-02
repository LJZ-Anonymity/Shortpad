using Shortpad.Contracts.Models;
using Shortpad.Contracts.Mcp;
using Shortpad.Database.Core;

namespace Shortpad.Managers
{
    internal sealed class McpActionService : IMcpActionService
    {
        private readonly ButtonDatabase _db = new();

        private static readonly char[] WordSeparators = { ' ', '\t', '-', '_', '.', '(', ')', '[', ']', '+', '/', '\\' };

        public IReadOnlyList<ActionInfo> SearchByName(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return Array.Empty<ActionInfo>();

            var trimmed = keyword.Trim();
            var tokens = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var results = new List<ActionInfo>();

            foreach (var (data, tableName) in _db.GetAllButtons())
            {
                if (data.ActionType is not ActionType actionType)
                    continue;

                var title = data.Title ?? string.Empty;
                if (IsMatch(title, trimmed, tokens))
                {
                    results.Add(new ActionInfo(data.ButtonID, title, tableName, actionType));
                }
            }

            return results;
        }

        /// <summary>
        /// 三种匹配规则任一满足即可：
        /// 1. 标题包含关键词（原有行为）
        /// 2. 关键词等于标题的首字母缩写，如 CE 匹配 Cheat Engine
        /// 3. 关键词拆分后的每个词都出现在标题中，如 cheat engine 匹配 Cheat Engine
        /// </summary>
        private static bool IsMatch(string title, string keyword, string[] tokens)
        {
            if (title.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                return true;

            var initials = GetInitials(title);
            if (initials.Length > 0 &&
                string.Equals(initials, keyword.Replace(" ", string.Empty), StringComparison.OrdinalIgnoreCase))
                return true;

            return tokens.Length > 1 &&
                   tokens.All(t => title.Contains(t, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// 取各单词首字母，只取以英文字母开头的单词，避免中文字符被当作缩写的一部分
        /// </summary>
        private static string GetInitials(string title)
        {
            var words = title.Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries);
            var chars = words
                .Where(w => w.Length > 0 && char.IsAsciiLetter(w[0]))
                .Select(w => char.ToLowerInvariant(w[0]));

            return new string(chars.ToArray());
        }

        public ActionInfo? GetById(int buttonId, string tableName)
        {
            if (buttonId <= 0 || string.IsNullOrWhiteSpace(tableName))
                return null;

            if (!_db.TableExists(tableName))
                return null;

            var data = _db.GetButtonDataByID(buttonId, tableName);
            if (data is null || data.ActionType is not ActionType actionType)
                return null;

            return new ActionInfo(
                data.ButtonID,
                data.Title,
                tableName,
                actionType);
        }

        public async Task<ActionRunResult> RunAsync( int buttonId, string tableName)
        {
            if (buttonId <= 0 || string.IsNullOrWhiteSpace(tableName))
                return new ActionRunResult(false, "参数无效：buttonId 必须大于 0 且 tableName 不能为空。");

            if (!_db.TableExists(tableName))
                return new ActionRunResult(false, $"未找到数据表 '{tableName}'。");

            var data = _db.GetButtonDataByID(buttonId, tableName);
            if (data is null || data.ActionType is not ActionType actionType)
                return new ActionRunResult(false, $"未找到表 '{tableName}' 中 ID 为 {buttonId} 的有效动作。");

            // 拦截不允许通过 MCP 触发的动作类型
            if (IsBlockedActionType(actionType))
                return new ActionRunResult(false, $"动作类型 '{actionType}' 不允许通过 MCP 执行。");

            ActionManager actionManager = new();
            await actionManager.DoActionAsync(data, tableName);
            return new ActionRunResult(true, $"已触发动作 '{data.Title}'。");
        }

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
    }
}