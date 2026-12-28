using System.Windows;
using System.Runtime.InteropServices;
using Shortpad.Contracts.Models;
using Shortpad.Platform.Text;

namespace Shortpad.Services.Actions;

internal static class TextSnippetAction
{
    internal static Task<bool> RunAsync(ButtonData data)
    {
        if (string.IsNullOrEmpty(data.Location)) return Task.FromResult(false);
        bool paste = string.Equals(data.Data1, "paste", StringComparison.OrdinalIgnoreCase);
        bool Run()
        {
            try
            {
                nint target = paste ? WindowsTextPaste.CaptureTarget() : 0;
                if (paste && target == 0) return false;
                Clipboard.SetText(data.Location);
                return !paste || WindowsTextPaste.TryPaste(target);
            }
            catch (ExternalException) { return false; }
        }
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return Task.FromResult(false);
        return dispatcher.CheckAccess() ? Task.FromResult(Run()) : dispatcher.InvokeAsync(Run).Task;
    }
}
