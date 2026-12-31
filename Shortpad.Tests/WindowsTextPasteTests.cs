using Shortpad.Platform.Text;
using Shortpad.Platform.Windows;
using Xunit;

namespace Shortpad.Tests;

public sealed class WindowsTextPasteTests
{
    [Fact]
    public void InvalidTarget_IsRejectedWithoutPasting()
    {
        var target = new TextPasteTarget(new ForegroundWindowIdentity(0, 0, 0), 0);

        Assert.False(WindowsTextPaste.SupportsPaste(target));
        Assert.False(WindowsTextPaste.TryRestore(target));
        Assert.False(WindowsTextPaste.IsFocused(target));
        Assert.False(WindowsTextPaste.TryPaste(target));
    }
}
