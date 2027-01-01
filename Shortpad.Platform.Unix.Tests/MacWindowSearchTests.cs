using Shortpad.Platform.Unix;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class MacWindowSearchTests
{
    [Fact]
    public void AccessibilityTitleRequiresUniqueMatchingBounds()
    {
        var bounds = new MacWindowNative.WindowRect
        {
            Origin = new() { X = -100, Y = 20 }, Size = new() { Width = 600, Height = 400 }
        };
        var shifted = bounds;
        shifted.Origin.X += 0.5;
        Assert.Equal("窗口", MacWindowNative.MatchTitle(bounds, [(shifted, "窗口")]));
        Assert.Null(MacWindowNative.MatchTitle(bounds, [(bounds, "窗口"), (shifted, "另一个")]));
        shifted.Size.Width += 5;
        Assert.Null(MacWindowNative.MatchTitle(bounds, [(shifted, "窗口")]));
    }

    [Fact]
    public void SnapshotFiltersUnidentifiedWindowsAndHonorsCancellation()
    {
        MacWindowInfo[] rows = [new(1, 123, "标题"), new(1, 123, "重复"),
            new(2, 456, "未知"), new(3, 123, ""), new(0, 123, "无编号")];
        var search = new MacWindowSearch(_ => rows, pid => pid == 123 ? ("app", 10) : null, (_, _) => true);
        var target = Assert.Single(search.Snapshot(default));
        Assert.Equal((nint)1, target.Handle);
        Assert.Equal(10, target.ProcessStartUtcTicks);
        Assert.Null(search.Read(0));
        Assert.Empty(search.Snapshot(new CancellationToken(true)));
    }

    [Fact]
    public void ActivationRejectsReusedChangedAndAmbiguousWindows()
    {
        MacWindowInfo[] rows = [new(42, 123, "窗口")];
        long start = 10;
        var activated = new List<(uint, string)>();
        var search = new MacWindowSearch(_ => rows, _ => ("app", start),
            (pid, title) => { activated.Add((pid, title)); return true; });
        var target = Assert.Single(search.Snapshot(default));
        Assert.True(search.Activate(target));
        start++;
        Assert.False(search.Activate(target));
        start--;
        rows = [new(42, 123, "新标题")];
        Assert.False(search.Activate(target));
        rows = [new(42, 123, "窗口"), new(43, 123, "窗口")];
        Assert.False(search.Activate(target));
        rows = [];
        Assert.False(search.Activate(target));
        Assert.Single(activated);
    }

    [Fact]
    public void NativeFactoryDoesNotLoadMacFrameworksOnOtherSystems()
    {
        if (!OperatingSystem.IsMacOS()) Assert.Null(MacWindowSearch.TryCreate());
    }

    [Fact]
    public void CancellationReachesNativeSnapshotAndDiscardsPartialResults()
    {
        using var cancellation = new CancellationTokenSource();
        var search = new MacWindowSearch(token =>
        {
            Assert.Equal(cancellation.Token, token);
            cancellation.Cancel();
            return [new(1, 123, "窗口")];
        }, _ => ("app", 10), (_, _) => true);
        Assert.Empty(search.Snapshot(cancellation.Token));
    }
}
