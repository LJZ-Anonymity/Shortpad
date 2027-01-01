using Shortpad.Platform.Interaction;
using Shortpad.Platform.Text;
using Shortpad.Platform.Windows;

namespace Shortpad.Platform.Windows;

public sealed class WindowsWindowInteraction : IWindowInteraction
{
    public WindowIdentity? CaptureWindow() => ForegroundWindow.Capture();
    public TextInputTarget? CaptureTextTarget() => WindowsTextPaste.Capture();
    public bool TryRestore(TextInputTarget target) => WindowsTextPaste.TryRestore(target);
    public bool IsFocused(TextInputTarget target) => WindowsTextPaste.IsFocused(target);
    public bool SupportsPaste(TextInputTarget target) => WindowsTextPaste.SupportsPaste(target);
    public bool TryPaste(TextInputTarget target) => WindowsTextPaste.TryPaste(target);
}
