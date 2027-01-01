using SharpHook;
using Shortpad.Input.SharpHook;
using Shortpad.Platform.Input;

namespace Shortpad.Managers.Platform;

internal static class GlobalInputSessions
{
    internal static IGlobalInputSession Create(EventHandler<KeyboardHookEventArgs> keyPressed,
        EventHandler<KeyboardHookEventArgs> keyReleased, EventHandler<MouseHookEventArgs> mouseMoved,
        EventHandler<MouseHookEventArgs> mousePressed, EventHandler<MouseHookEventArgs> mouseReleased)
        => new SharpHookInputSession(keyPressed, keyReleased, mouseMoved, mousePressed, mouseReleased);
}
