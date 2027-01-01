using Shortpad.Contracts.Models;

namespace Shortpad.Actions;

// 仅检查编辑器就绪状态。路径可能离线，也可能是 Shell 命令或 URI 协议。
public static class ActionEditorValidation
{
    public static int ReadSelectionIndex(string? value, int count) =>
        int.TryParse(value, out int index) && index >= 0 && index < count ? index : count > 0 ? 0 : -1;

    public static bool IsReady(ActionType type, string? location)
    {
        if (string.IsNullOrWhiteSpace(location)) return false;
        string text = location.Trim();
        return type != ActionType.OpenWebsite ||
            !text.Equals("https://", StringComparison.OrdinalIgnoreCase) &&
            !text.Equals("http://", StringComparison.OrdinalIgnoreCase);
    }

}
