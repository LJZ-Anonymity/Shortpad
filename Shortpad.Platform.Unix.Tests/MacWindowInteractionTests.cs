using Shortpad.Platform.Interaction;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class MacWindowInteractionTests
{
    [Fact]
    public void CaptureRequiresStableFocusAndUniqueProcessTitle()
    {
        var target = new OpenWindowTarget(42, 123, "窗口", "app") { ProcessStartUtcTicks = 10 };
        (uint, string)? active = (123, "窗口");
        OpenWindowTarget[] rows = [target];
        var interaction = new MacWindowInteraction(() => active, () => rows);
        Assert.Equal(new WindowIdentity(42, 123, 10), interaction.CaptureWindow());
        rows = [target, target with { Handle = 43 }];
        Assert.Null(interaction.CaptureWindow());
        rows = [target with { ProcessStartUtcTicks = null }];
        Assert.Null(interaction.CaptureWindow());
        rows = [target];
        int reads = 0;
        var changing = new MacWindowInteraction(() => ++reads == 1 ? active : (456u, "其他"), () => rows);
        Assert.Null(changing.CaptureWindow());
        active = null;
        Assert.Null(interaction.CaptureWindow());
    }

    [Fact]
    public void TextInputIsUnavailableWithoutVerifiedControlIdentity()
    {
        var interaction = new MacWindowInteraction(() => null, () => []);
        var target = new TextInputTarget(new WindowIdentity(42, 123, 10), 1);
        Assert.Null(interaction.CaptureTextTarget());
        Assert.False(interaction.TryRestore(target));
        Assert.False(interaction.IsFocused(target));
        Assert.False(interaction.SupportsPaste(target));
        Assert.False(interaction.TryPaste(target));
    }
}
