using Shortpad.Managers.Platform;
using System.Windows;
using System.Runtime.InteropServices;
using Shortpad.Contracts.Models;
using Shortpad.Platform.Interaction;

namespace Shortpad.Services.Actions;

internal static class TextSnippetAction
{
    internal static Task<bool> RunAsync(ButtonData data, WindowIdentity? originalWindow = null,
        TextInputTarget? target = null)
    {
        if (string.IsNullOrEmpty(data.Location) || Application.Current?.Dispatcher is not { } dispatcher)
            return Task.FromResult(false);

        async Task<bool> Run()
        {
            try
            {
                bool paste = string.Equals(data.Data1, "paste", StringComparison.OrdinalIgnoreCase);
                if (paste)
                {
                    target ??= WindowInteractions.Current.CaptureTextTarget();
                    if (target == null || (originalWindow != null && target.Window != originalWindow) ||
                        !WindowInteractions.Current.SupportsPaste(target) || !WindowInteractions.Current.TryRestore(target)) return false;

                    // 激活窗口后等待原焦点恢复，超时则取消。
                    for (int i = 0; i < 10 && !WindowInteractions.Current.IsFocused(target); i++)
                        await Task.Delay(25);
                    if (!WindowInteractions.Current.IsFocused(target)) return false;
                }
                Clipboard.SetText(data.Location);
                return !paste || WindowInteractions.Current.TryPaste(target!);
            }
            catch (ExternalException) { return false; }
        }

        return dispatcher.CheckAccess() ? Run() : dispatcher.InvokeAsync(Run).Task.Unwrap();
    }
}
