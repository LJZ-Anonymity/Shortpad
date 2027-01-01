using Shortpad.Platform.Interaction;
using Shortpad.Platform.Windows;
using Xunit;

namespace Shortpad.Tests;

public sealed class WindowsTextPasteTests
{
    [Fact]
    public void InvalidTarget_IsRejectedWithoutPasting()
    {
        var target = new TextInputTarget(new WindowIdentity(0, 0, 0), 0);
        IWindowInteraction interaction = new WindowsWindowInteraction();

        Assert.False(interaction.SupportsPaste(target));
        Assert.False(interaction.TryRestore(target));
        Assert.False(interaction.IsFocused(target));
        Assert.False(interaction.TryPaste(target));
    }
}
