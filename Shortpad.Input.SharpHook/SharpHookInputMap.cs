using SharpHook.Data;
using Shortpad.Platform.Input;

namespace Shortpad.Input.SharpHook;

public static class SharpHookInputMap
{
    private static readonly Dictionary<KeyCode, InputKey> Keys = CreateKeys();

    private static Dictionary<KeyCode, InputKey> CreateKeys()
    {
        var keys = new Dictionary<KeyCode, InputKey>
        {
            [KeyCode.VcEscape] = InputKey.Escape,
            [KeyCode.VcLeftControl] = InputKey.LeftControl,
            [KeyCode.VcRightControl] = InputKey.RightControl
        };
        for (int i = 1; i <= 24; i++)
            if (Enum.TryParse<KeyCode>("VcF" + i, out var key))
                keys[key] = InputKey.Function(0x70 + i - 1);
        return keys;
    }

    public static InputKey Key(KeyCode key) => Keys.TryGetValue(key, out var mapped) ? mapped : new InputKey(-1 - (int)key);

    public static InputMouseButton Button(MouseButton button) => button switch
    {
        MouseButton.Button1 => InputMouseButton.Left,
        MouseButton.Button2 => InputMouseButton.Right,
        MouseButton.Button3 => InputMouseButton.Middle,
        MouseButton.Button4 => InputMouseButton.X1,
        MouseButton.Button5 => InputMouseButton.X2,
        _ => InputMouseButton.Other
    };

    public static InputModifiers Modifiers(EventMask mask) =>
        ((mask & EventMask.Ctrl) != 0 ? InputModifiers.Control : 0) |
        ((mask & EventMask.Alt) != 0 ? InputModifiers.Alt : 0) |
        ((mask & EventMask.Shift) != 0 ? InputModifiers.Shift : 0) |
        ((mask & EventMask.Meta) != 0 ? InputModifiers.Meta : 0);
}
