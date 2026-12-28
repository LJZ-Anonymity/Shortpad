using System.Windows;
using System.Runtime.InteropServices;
using Shortpad.Contracts.Models;
using Shortpad.Platform.Text;
using Shortpad.Platform.Windows;

namespace Shortpad.Services.Actions;

/// <summary>执行文本片段动作：复制到剪贴板，按配置直接粘贴到原窗口。</summary>
internal static class TextSnippetAction
{
    internal static Task<bool> RunAsync(ButtonData data, ForegroundWindowIdentity? originalWindow = null)
    {
        if (string.IsNullOrEmpty(data.Location)) return Task.FromResult(false);
        bool paste = string.Equals(data.Data1, "paste", StringComparison.OrdinalIgnoreCase);
        bool Run()
        {
            try
            {
                // 粘贴前先锁定目标窗口，防止 Shortpad 自身抢走焦点导致内容贴错位置。
                nint target = paste ? WindowsTextPaste.CaptureTarget(originalWindow) : 0;
                if (paste && target == 0) return false;
                Clipboard.SetText(data.Location);
                return !paste || WindowsTextPaste.TryPaste(target, originalWindow);
            }
            catch (ExternalException) { return false; }
        }
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return Task.FromResult(false);
        // 剪贴板属于 OLE/UI 线程，必须在 WPF Dispatcher 上执行。
        return dispatcher.CheckAccess() ? Task.FromResult(Run()) : dispatcher.InvokeAsync(Run).Task;
    }
}
