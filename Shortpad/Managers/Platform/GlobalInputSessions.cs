using Shortpad.Input.SharpHook;
using Shortpad.Platform.Input;

namespace Shortpad.Managers.Platform;

internal static class GlobalInputSessions
{
    internal static IGlobalInputSession Create(EventHandler<GlobalKeyEvent> keyPressed,
        EventHandler<GlobalKeyEvent> keyReleased, EventHandler<GlobalMouseEvent> mouseMoved,
        EventHandler<GlobalMouseEvent> mousePressed, EventHandler<GlobalMouseEvent> mouseReleased)
        => new SharpHookInputSession(keyPressed, keyReleased, mouseMoved, mousePressed, mouseReleased);
}
