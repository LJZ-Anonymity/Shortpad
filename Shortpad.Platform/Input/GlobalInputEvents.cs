namespace Shortpad.Platform.Input;

public readonly record struct InputKey(int Value)
{
    public static InputKey Escape => new(0x1B);
    public static InputKey LeftControl => new(0xA2);
    public static InputKey RightControl => new(0xA3);

    public static InputKey Function(int virtualKey)
    {
        if (virtualKey is < 0x70 or > 0x87) throw new ArgumentOutOfRangeException(nameof(virtualKey));
        return new(virtualKey);
    }
}

public enum InputMouseButton { Other, Left, Right, Middle, X1, X2 }

[Flags]
public enum InputModifiers { None = 0, Control = 1, Alt = 2, Shift = 4, Meta = 8 }

public sealed class GlobalKeyEvent(InputKey key, InputModifiers modifiers, bool simulated) : EventArgs
{
    public InputKey Key { get; } = key;
    public InputModifiers Modifiers { get; } = modifiers;
    public bool IsSimulated { get; } = simulated;
    public bool Suppress { get; set; }
}

public sealed class GlobalMouseEvent(InputMouseButton button, int x, int y, InputModifiers modifiers, bool simulated) : EventArgs
{
    public InputMouseButton Button { get; } = button;
    public int X { get; } = x;
    public int Y { get; } = y;
    public InputModifiers Modifiers { get; } = modifiers;
    public bool IsSimulated { get; } = simulated;
    public bool Suppress { get; set; }
}
