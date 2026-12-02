using Shortpad.Contracts.Models;

namespace Shortpad.Contracts.Mcp
{
    /// <summary>
    /// 动作的只读摘要，供 MCP 等外部模块使用，不暴露主项目内部类型
    /// </summary>
    public sealed record ActionInfo(
        int ButtonId,
        string Name,
        string TableName,
        ActionType ActionType);
}