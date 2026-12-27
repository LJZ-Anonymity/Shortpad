using Shortpad.Contracts.Models;
using System.Windows.Input;

namespace Shortpad.Services.Actions;

// Editor readiness only. Paths may be offline, shell commands or URI protocols.
internal static class ActionEditorValidation
{
    internal static int ReadSelectionIndex(string? value, int count) =>
        int.TryParse(value, out int index) && index >= 0 && index < count ? index : count > 0 ? 0 : -1;

    internal static bool IsReady(ActionType type, string? location)
    {
        if (string.IsNullOrWhiteSpace(location)) return false;
        string text = location.Trim();
        return type != ActionType.OpenWebsite ||
            !text.Equals("https://", StringComparison.OrdinalIgnoreCase) &&
            !text.Equals("http://", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsSaveShortcut(Key key, ModifierKeys modifiers, bool editingText) =>
        key == Key.S && (modifiers == ModifierKeys.Control ||
            modifiers == ModifierKeys.None && !editingText);
}
