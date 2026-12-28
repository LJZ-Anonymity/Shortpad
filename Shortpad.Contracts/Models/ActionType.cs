namespace Shortpad.Contracts.Models
{
    /// <summary>
    /// 动作类型。
    /// </summary>
    public enum ActionType
    {
        OpenFile = 0,      // 打开文件/文件夹
        OpenWebsite = 1,
        // 2 was OpenFiles. Preserve the remaining persisted values.
        OpenUwpApp = 3,
        OpenUri = 4,
        LoadPlugin = 5,
        OpenActionPage = 6,
        ExecuteCommand = 7,
        TextSnippet = 8,
        ActionSequence = 9
    }

    public static class ActionTypeNames
    {
        // Existing databases and MCP settings may contain the former enum name.
        public static bool TryParse(string? value, out ActionType type)
        {
            if (string.Equals(value, "LoadExtension", StringComparison.OrdinalIgnoreCase))
            {
                type = ActionType.LoadPlugin;
                return true;
            }
            return Enum.TryParse(value, true, out type) && Enum.IsDefined(type);
        }
    }

    /*
     * 各 ActionType 对应的 ButtonData 字段语义约定：
     *
     * OpenFile：
     *   Location：单个路径，或带版本标记的目标列表
     *   Data1：是否用管理员身份运行（True/False）
     *   Data2：是否打开当前存在的窗口（True/False）
     *   Data3：打开窗口时设置窗口的状态（0=Normal / 1=Minimized / 2=Maximized）
     *
     * OpenWebsite：
     *   Location：网页地址
     *   Data1：使用浏览器类型（0~7）
     *   Data2：自定义浏览器地址
     *
     * LoadPlugin：
     *   Location：扩展程序的绝对路径
     *
     * OpenUri：
     *   Location：协议命令，如 weixin://launchapplet/?app_id=xxx
     *   Data1：是否用管理员身份运行（True/False）
     *   Data3：窗口状态（0/1/2）
     * ExecuteCommand：
     *   Location 为单行命令正文，
     *   Data1/2/3 留空。
     */
}
