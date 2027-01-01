using Shortpad.Platform.Interaction;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class UnixX11WindowInteractionTests
{
    [Theory]
    [InlineData("_NET_ACTIVE_WINDOW(WINDOW): window id # 0x1234\n", 0x1234)]
    [InlineData("_NET_ACTIVE_WINDOW(WINDOW): window id # 0x0", null)]
    [InlineData("_NET_ACTIVE_WINDOW: not found.", null)]
    [InlineData("_NET_ACTIVE_WINDOW(WINDOW): window id # 0x100000000", null)]
    public void ParsesOnlyValidActiveWindowIds(string output, int? expected)
    {
        Assert.Equal(expected.HasValue ? (nint?)expected.Value : null, UnixX11WindowInteraction.ParseActiveWindow(output));
    }

    [Fact]
    public void CapturesOnlyStableIdentifiedWindow()
    {
        var target = new OpenWindowTarget(42, 123, "标题", "app") { ProcessStartUtcTicks = 100 };
        int reads = 0;
        var interaction = new UnixX11WindowInteraction(() => { reads++; return 42; }, _ => target);
        Assert.Equal(new WindowIdentity(42, 123, 100), interaction.CaptureWindow());
        Assert.Equal(2, reads);
        Assert.Null(interaction.CaptureTextTarget());

        var changing = new UnixX11WindowInteraction(() => ++reads == 3 ? 42 : 43, _ => target);
        Assert.Null(changing.CaptureWindow());
        var missing = new UnixX11WindowInteraction(() => 42, _ => target with { ProcessStartUtcTicks = null });
        Assert.Null(missing.CaptureWindow());
        var reused = new UnixX11WindowInteraction(() => 42, _ => target with { Handle = 43 });
        Assert.Null(reused.CaptureWindow());
    }

    [Fact]
    public void DoesNotClaimTextControlSupport()
    {
        var interaction = new UnixX11WindowInteraction(() => 42, _ => null);
        var target = new TextInputTarget(new WindowIdentity(42, 123, 100), 99);
        Assert.False(interaction.TryRestore(target));
        Assert.False(interaction.IsFocused(target));
        Assert.False(interaction.SupportsPaste(target));
        Assert.False(interaction.TryPaste(target));
    }
}
