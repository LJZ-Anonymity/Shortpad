using Shortpad.Contracts.Models;
using Shortpad.Helpers.Common;
using Shortpad.Services.Radial;
using Shortpad.Views.Radial;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Shortpad.Tests;

public sealed class RadialLayoutTests
{
    private static ButtonData Data() => new() { ButtonID = 7, Title = "测试", ActionType = ActionType.OpenFile, Data1 = "test" };
    private static RadialActionRef Ref(ButtonData data) => new("common", data.ButtonID, RadialLayoutResolver.Fingerprint(data), data.Title);
    private static RadialLayout Layout(ButtonData data) => RadialLayoutResolver.Resolve(2, 3,
        new RadialActionRef?[] { Ref(data), null, null, null, null, null, null, null }, null, _ => true);

    [Fact]
    public void Slots_UseExplicitOverridesAndNeverFallBackForInvalidReferences()
    {
        var a = Ref(Data());
        var invalid = a with { ButtonId = 99 };
        var global = Enumerable.Repeat<RadialActionRef?>(a, 8).ToArray();
        var scene = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), 8).ToArray();
        scene[1] = new(RadialSlotMode.Disabled);
        scene[2] = new(RadialSlotMode.Action, invalid);
        scene[3] = new(RadialSlotMode.Action, null);
        var result = RadialLayoutResolver.Resolve(1, 2, global, scene, x => x.ButtonId != 99);
        Assert.Equal((byte)0xF1, result.EnabledMask);
        Assert.Null(result.Slots[1]);
        Assert.Null(result.Slots[2]);
        Assert.Throws<ArgumentException>(() => RadialLayoutResolver.Resolve(1, 2, [], null, _ => true));
    }

    [Fact]
    public async Task Commit_ConsumesOnceAndRevalidatesIdentityAndContext()
    {
        var data = Data();
        var state = new RadialExecutionContext(2, 3, true);
        int calls = 0;
        var gate = new RadialCommitGate(() => state, _ => Task.FromResult<ButtonData?>(data),
            (_, _) => { calls++; return Task.FromResult(true); });
        var commit = new RadialUpdate(RadialStatus.Committed, 1, RadialDirection.N);
        gate.Begin(1, Layout(data));
        Assert.True(await gate.CommitAsync(commit));
        Assert.False(await gate.CommitAsync(commit));
        gate.Begin(1, Layout(data));
        data.UsedTimes++;
        Assert.True(await gate.CommitAsync(commit));
        gate.Begin(1, Layout(data));
        data.Data1 = "changed";
        Assert.False(await gate.CommitAsync(commit));
        gate.Begin(1, Layout(data));
        state = state with { WindowIdentity = 4 };
        Assert.False(await gate.CommitAsync(commit));
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task CancelWhileLookupPending_PreventsExecution()
    {
        var data = Data();
        var lookup = new TaskCompletionSource<ButtonData?>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var gate = new RadialCommitGate(() => new(2, 3, true), _ => lookup.Task,
            (_, _) => { calls++; return Task.FromResult(true); });
        gate.Begin(1, Layout(data));
        var pending = gate.CommitAsync(new(RadialStatus.Committed, 1, RadialDirection.N));
        gate.Cancel();
        lookup.SetResult(data);
        Assert.False(await pending);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Overlay_RendersWithoutActivationOrHitTesting()
    {
        WpfTestHost.Run(() =>
        {
            var window = new RadialMenuWindow(10, Layout(Data()), new Point(150, 150)) { Opacity = 0 };
            Assert.False(window.ShowActivated);
            Assert.False(window.IsHitTestVisible);
            var surface = Assert.IsType<RadialMenuSurface>(window.Content);
            window.Preview(new(RadialStatus.Tracking, 9, RadialDirection.E));
            Assert.Null(surface.Highlight);
            window.Preview(new(RadialStatus.Tracking, 10, RadialDirection.N));
            Assert.Equal(RadialDirection.N, surface.Highlight);
            surface.Measure(new Size(300, 300));
            surface.Arrange(new Rect(0, 0, 300, 300));
            foreach (int dpi in new[] { 96, 144 })
            {
                var bitmap = new RenderTargetBitmap(300 * dpi / 96, 300 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                bitmap.Render(surface);
                var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
                bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                Assert.Contains(pixels, x => x != 0);
            }
            window.Close();
        });
    }
}
