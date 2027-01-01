using SharpHook.Data;
using Shortpad.Input.SharpHook;
using Shortpad.Platform.Input;
using Xunit;

namespace Shortpad.Tests;

public sealed class SharpHookInputMapTests
{
    [Fact]
    public void KeysPreserveTriggersAndDistinctOtherKeys()
    {
        Assert.Equal(InputKey.Escape, SharpHookInputMap.Key(KeyCode.VcEscape));
        Assert.Equal(InputKey.LeftControl, SharpHookInputMap.Key(KeyCode.VcLeftControl));
        Assert.Equal(InputKey.RightControl, SharpHookInputMap.Key(KeyCode.VcRightControl));
        for (int i = 1; i <= 24; i++)
            Assert.Equal(InputKey.Function(0x70 + i - 1), SharpHookInputMap.Key(Enum.Parse<KeyCode>("VcF" + i)));
        Assert.NotEqual(SharpHookInputMap.Key(KeyCode.VcA), SharpHookInputMap.Key(KeyCode.VcB));
        Assert.NotEqual(SharpHookInputMap.Key(KeyCode.VcA), InputKey.Escape);
    }

    [Fact]
    public void ButtonsAndModifiersPreserveRouting()
    {
        Assert.Equal(InputMouseButton.Left, SharpHookInputMap.Button(MouseButton.Button1));
        Assert.Equal(InputMouseButton.Right, SharpHookInputMap.Button(MouseButton.Button2));
        Assert.Equal(InputMouseButton.Middle, SharpHookInputMap.Button(MouseButton.Button3));
        Assert.Equal(InputMouseButton.X1, SharpHookInputMap.Button(MouseButton.Button4));
        Assert.Equal(InputMouseButton.X2, SharpHookInputMap.Button(MouseButton.Button5));
        Assert.Equal(InputModifiers.None, SharpHookInputMap.Modifiers(0));
        Assert.Equal(InputModifiers.Control | InputModifiers.Alt | InputModifiers.Shift | InputModifiers.Meta,
            SharpHookInputMap.Modifiers(EventMask.Ctrl | EventMask.Alt | EventMask.Shift | EventMask.Meta));
    }
}
