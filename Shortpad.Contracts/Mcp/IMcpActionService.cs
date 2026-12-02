namespace Shortpad.Contracts.Mcp
{
    public interface IMcpActionService
    {
        /// <summary>
        /// 按名称关键词搜索动作，遍历所有表
        /// </summary>
        IReadOnlyList<ActionInfo> SearchByName(string keyword);

        /// <summary>
        /// 按 ID 获取单个动作，未找到返回 null
        /// </summary>
        ActionInfo? GetById(int buttonId, string tableName);

        /// <summary>
        /// 按 ID 和表名执行动作
        /// </summary>
        Task<ActionRunResult> RunAsync(int buttonId, string tableName);
    }
    public sealed record ActionRunResult(bool Success, string Message);
}