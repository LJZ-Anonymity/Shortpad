using System.Windows.Media.Imaging;
using Shortpad.Contracts.Models;
using Shortpad.Services.Radial;
using Shortpad.Views.Radial;
using System.Windows.Media;
using Shortpad.Input;
using System.Windows;
using Xunit;

namespace Shortpad.Tests;

public sealed class RadialLayoutTests
{
    private static ButtonData Data() => new() { ButtonID = 7, Title = "测试", ActionType = ActionType.OpenFile, Data1 = "test" };
    private static RadialActionRef Ref(ButtonData data) => new("common", data.ButtonID, RadialLayoutResolver.Fingerprint(data), data.Title);
    private static RadialLayout Layout(ButtonData data) => RadialLayoutResolver.Resolve(2, 3,
        new RadialActionRef?[] { Ref(data), null, null, null, null, null, null, null }, null, _ => true);

    [Fact]
    public void SceneInheritsCommonThenGlobalWithoutOverridingExplicitDisable()
    {
        var a = Ref(Data());
        var b = a with { ButtonId = 8 };
        var global = Enumerable.Repeat<RadialActionRef?>(a, RadialGeometry.SlotCount).ToArray();
        var common = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), global.Length).ToArray();
        var scene = common.ToArray();
        common[0] = new(RadialSlotMode.Action, b);
        common[1] = new(RadialSlotMode.Disabled);
        scene[2] = new(RadialSlotMode.Disabled);
        scene[3] = new(RadialSlotMode.Action, b);
        var result = RadialLayoutResolver.Resolve(1, 2, global, scene, _ => true, common);
        Assert.Equal(b, result.Slots[0]);
        Assert.Null(result.Slots[1]);
        Assert.Null(result.Slots[2]);
        Assert.Equal(b, result.Slots[3]);
        Assert.Equal(a, result.Slots[4]);
        Assert.Null(RadialLayoutResolver.Resolve(1, 2, global, scene, x => x != b, common).Slots[0]);
    }

    [Fact]
    public void RemoveInvalid_ClearsOnlyMissingBindingsWithoutInheritingAnotherAction()
    {
        var good = Ref(Data());
        var missing = good with { ButtonId = 99 };
        var config = RadialConfiguration.Default();
        config.Global[0] = good;
        config.Global[1] = missing;
        var scene = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), config.Global.Length).ToArray();
        scene[0] = new(RadialSlotMode.Action, missing);
        config.Scenes["scene"] = scene;
        var cleaned = RadialLayoutResolver.RemoveInvalid(config, a => a == good);
        Assert.Equal(good, cleaned.Global[0]);
        Assert.Null(cleaned.Global[1]);
        Assert.Equal(RadialSlotMode.Disabled, cleaned.Scenes["scene"][0].Mode);
        Assert.Null(RadialLayoutResolver.Resolve(1, 2, cleaned.Global, cleaned.Scenes["scene"], _ => true).Slots[0]);
        Assert.Equal(missing, config.Global[1]);
        Assert.Same(cleaned, RadialLayoutResolver.RemoveInvalid(cleaned, a => a == good));
    }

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
        Assert.Equal(0xF1u, result.EnabledMask);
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

    [Fact]
    public void Overlay_DrawsActionIconAlongsideTitle()
    {
        WpfTestHost.Run(() =>
        {
            var layout = Layout(Data());
            byte[] Render(bool withIcon)
            {
                var surface = new RadialMenuSurface(layout)
                {
                    EditMode = true,
                    IconResolver = withIcon ? _ => Shortpad.UI.Media.LucideIcons.File : null
                };
                surface.Measure(new Size(480, 480));
                surface.Arrange(new Rect(0, 0, 480, 480));
                var bitmap = new RenderTargetBitmap(480, 480, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(surface);
                var pixels = new byte[480 * 480 * 4];
                bitmap.CopyPixels(pixels, 480 * 4, 0);
                return pixels;
            }
            Assert.False(Render(false).SequenceEqual(Render(true)));
        });
    }

    [Fact]
    public void Overlay_ExtendedRingHiddenUntilHoverAndVisibleInEditor()
    {
        WpfTestHost.Run(() =>
        {
            var data = Data();
            var global = new RadialActionRef?[24];
            global[16] = Ref(data);
            var layout = RadialLayoutResolver.Resolve(2, 3, global, null, _ => true);
            var window = new RadialMenuWindow(10, layout, new Point(150, 150)) { Opacity = 0 };
            var surface = Assert.IsType<RadialMenuSurface>(window.Content);
            surface.Measure(new Size(300, 300));
            surface.Arrange(new Rect(0, 0, 300, 300));
            byte AlphaAtOuter()
            {
                // Invalidation is deferred until the next WPF layout/render pass.
                surface.Measure(new Size(300, 300));
                surface.Arrange(new Rect(0, 0, 300, 300));
                surface.UpdateLayout();
                var bitmap = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(surface);
                var pixel = new byte[4];
                bitmap.CopyPixels(new Int32Rect(150, 25, 1, 1), pixel, 4, 0);
                return pixel[3];
            }
            Assert.Equal(0, AlphaAtOuter());
            window.Preview(new(RadialStatus.Tracking, 10, RadialDirection.N, 2, true));
            Assert.True(AlphaAtOuter() > 0);
            window.Preview(new(RadialStatus.Tracking, 10, RadialDirection.N, 1, false));
            Assert.Equal(0, AlphaAtOuter());
            surface.EditMode = true;
            surface.InvalidateVisual();
            Assert.True(AlphaAtOuter() > 0);
            window.Close();
        });
    }
}
