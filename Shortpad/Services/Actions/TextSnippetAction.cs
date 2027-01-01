using Shortpad.Managers.Platform;
using System.Windows;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Shortpad.Contracts.Models;
using Shortpad.Platform.Interaction;
using Shortpad.Platform.Text;
using Shortpad.Actions;

namespace Shortpad.Services.Actions;

internal static class TextSnippetAction
{
    private sealed class WpfTextClipboard : ITextClipboard
    {
        public void SetText(string text) => Clipboard.SetText(text);
    }

    private static readonly ITextClipboard ClipboardAdapter = new WpfTextClipboard();

    internal static Task<bool> RunAsync(ButtonData data, WindowIdentity? originalWindow = null,
        TextInputTarget? target = null, CancellationToken token = default)
    {
        if (string.IsNullOrEmpty(data.Location) || Application.Current?.Dispatcher is not { } dispatcher)
            return Task.FromResult(false);

        async Task<bool> Run()
        {
            try
            {
                return await TextSnippetRunner.RunAsync(data.Location,
                    string.Equals(data.Data1, "paste", StringComparison.OrdinalIgnoreCase),
                    ClipboardAdapter, WindowInteractions.Current, originalWindow, target, token: token);
            }
            catch (ExternalException) { return false; }
        }

        return dispatcher.CheckAccess() ? Run() : dispatcher.InvokeAsync(Run, DispatcherPriority.Normal, token).Task.Unwrap();
    }
}
