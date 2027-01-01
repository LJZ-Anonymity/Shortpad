using Shortpad.Managers.Platform;
using System.Windows;
using System.Windows.Interop;
using Shortpad.Platform.Interaction;

namespace Shortpad.Services.Actions;

internal sealed class TextPasteFocusTracker
{
    public TextInputTarget? Target { get; private set; }

    public TextPasteFocusTracker(Window window)
    {
        HwndSource? source = null;
        void Initialized(object? sender, EventArgs args)
        {
            source = (HwndSource?)PresentationSource.FromVisual(window);
            source?.AddHook(HandleMessage);
        }
        nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
        {
            // 鼠标激活窗口前记录外部输入焦点。
            if (message == 0x0021) Capture();
            return 0;
        }
        window.SourceInitialized += Initialized;
        window.Closed += (_, _) =>
        {
            source?.RemoveHook(HandleMessage);
            window.SourceInitialized -= Initialized;
        };
    }

    public void Capture()
    {
        if (WindowInteractions.Current.CaptureTextTarget() is { } target) Target = target;
    }
}
