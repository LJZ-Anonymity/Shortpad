using Shortpad.Platform.Interaction;
using Shortpad.Platform.Text;

namespace Shortpad.Actions;

public static class TextSnippetRunner
{
    public static async Task<bool> RunAsync(string? text, bool paste, ITextClipboard clipboard,
        IWindowInteraction windows, WindowIdentity? originalWindow = null, TextInputTarget? target = null,
        Func<TimeSpan, Task>? delay = null)
    {
        if (string.IsNullOrEmpty(text)) return false;
        if (paste)
        {
            target ??= windows.CaptureTextTarget();
            if (target == null || (originalWindow != null && target.Window != originalWindow) ||
                !windows.SupportsPaste(target) || !windows.TryRestore(target)) return false;

            for (int i = 0; i < 10 && !windows.IsFocused(target); i++)
                await (delay ?? Task.Delay)(TimeSpan.FromMilliseconds(25));
            if (!windows.IsFocused(target)) return false;
        }

        clipboard.SetText(text);
        return !paste || windows.TryPaste(target!);
    }
}
