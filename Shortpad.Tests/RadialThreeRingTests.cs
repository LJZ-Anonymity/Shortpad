using Shortpad.Contracts.Models;
using Shortpad.Services.Radial;
using Shortpad.Input;
using Xunit;

namespace Shortpad.Tests;

public sealed class RadialThreeRingTests
{
    [Theory]
    [InlineData(300, 40, 0)]
    [InlineData(300, 80, 8)]
    [InlineData(300, 125, 16)]
    [InlineData(300, 151, -1)]
    [InlineData(420, 56, 0)]
    [InlineData(420, 112, 8)]
    [InlineData(420, 175, 16)]
    public void Geometry_UsesSameRingBoundariesAtDifferentSizes(double diameter, double radius, int expected)
    {
        Assert.Equal(expected, RadialGeometry.HitSlot(default, new(0, -radius), diameter));
        if(expected >= 0)
            Assert.Equal(expected + 2, RadialGeometry.HitSlot(default, new(radius, 0), diameter));
    }

    [Fact]
    public void Selection_OnlyRevealsExtendedOnHoverAndReleaseUsesFinalPosition()
    {
        var m = new RadialMenuInputStateMachine(new(12, 20, 10000), 300);
        long token = m.Begin(default, 1, 8, 0xFFFFFFu).Token;
        var middle = m.Move(token, new(0, -80), 2, 8);
        Assert.Equal(8, middle.SlotIndex);
        Assert.False(middle.ExtendedVisible);
        var outer = m.Move(token, new(125, 0), 3, 8);
        Assert.Equal(18, outer.SlotIndex);
        Assert.True(outer.ExtendedVisible);
        Assert.False(m.Move(token, new(40, 0), 4, 8).ExtendedVisible);
        var up = m.Release(token, new(0, -125), 5, 8);
        Assert.Equal(RadialStatus.Committed, up.Status);
        Assert.Equal(16, up.SlotIndex);
        Assert.Equal(RadialStatus.Ignored, m.Release(token, default, 6, 8).Status);
    }

    [Fact]
    public void ExtendedRing_RemainsVisibleWhenPointerSkipsOutside()
    {
        var machine = new RadialMenuInputStateMachine(new(12, 20, 10000), 680);
        long token = machine.Begin(default, 1, 1, 1u << 16).Token;
        var outside = machine.Move(token, new(0, -400), 2, 1);
        Assert.True(outside.ExtendedVisible);
        Assert.Equal(-1, outside.SlotIndex);
        var inside = machine.Move(token, new(0, -280), 3, 1);
        Assert.True(inside.ExtendedVisible);
        Assert.Equal(16, inside.SlotIndex);
        Assert.False(machine.Move(token, new(0, -180), 4, 1).ExtendedVisible);
    }

    [Fact]
    public void Watchdog_GraceDoesNotConsumeQueuedPhysicalRelease()
    {
        var guard = new RadialReleaseWatchdog();
        Assert.False(guard.Observe(false, 100));
        Assert.False(guard.Observe(false, 249));
        Assert.True(guard.Observe(false, 250));
        Assert.False(guard.Observe(true, 251));
        Assert.False(guard.Observe(false, 252));
    }

    [Fact]
    public void Migration_PreservesOldBindingsAndSceneOverrides()
    {
        var data = new ButtonData { ButtonID = 7, Title = "Synthetic", ActionType = ActionType.OpenFile };
        var reference = new RadialActionRef("test", 7, RadialLayoutResolver.Fingerprint(data), data.Title);
        var legacy = RadialConfiguration.Default() with { Format = 1, Diameter = 300, Global = new RadialActionRef?[8] };
        legacy.Global[5] = reference;
        legacy.Scenes["editor"] = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), 8).ToArray();
        legacy.Scenes["editor"][5] = new(RadialSlotMode.Disabled);
        var upgraded = RadialConfigurationStore.Upgrade(legacy);
        Assert.Equal(5, upgraded.Format);
        Assert.Equal(24, upgraded.Global.Length);
        Assert.Equal(reference, upgraded.Global[5]);
        Assert.All(upgraded.Global.Skip(8), x => Assert.Null(x));
        Assert.Equal(RadialSlotMode.Disabled, upgraded.Scenes["editor"][5].Mode);
        Assert.All(upgraded.Scenes["editor"].Skip(8), x => Assert.Equal(RadialSlotMode.Inherit, x.Mode));
    }

    [Fact]
    public void Diameter_UpgradesOnceAndScalesHitRegions()
    {
        var old = RadialConfiguration.Default() with { Format = 2, Diameter = 420 };
        var upgraded = RadialConfigurationStore.Upgrade(old);
        Assert.Equal(1036, upgraded.Diameter, 8);
        Assert.Equal(1036, RadialConfigurationStore.Upgrade(upgraded).Diameter, 8);
        Assert.Equal(740, RadialConfiguration.Default().Diameter);
        Assert.Equal(0, RadialGeometry.HitSlot(default, new(0, -80), 600));
        Assert.Equal(8, RadialGeometry.HitSlot(default, new(0, -160), 600));
        Assert.Equal(16, RadialGeometry.HitSlot(default, new(0, -250), 600));
        Assert.Equal(-1, RadialGeometry.HitSlot(default, new(0, -330), 600));
    }

    [Fact]
    public async Task Host_ActualReleaseCommitsOnlySelectedOuterActionOnce()
    {
        var data = new ButtonData { ButtonID = 7, Title = "Synthetic", ActionType = ActionType.OpenFile };
        var reference = new RadialActionRef("test", 7, RadialLayoutResolver.Fingerprint(data), data.Title);
        var config = RadialConfiguration.Default() with { Enabled = true, TriggerKey = RadialTriggers.Right, Revision = 4 };
        config.Global[16] = reference;
        var ctx = new WindowContextSnapshot(10, 4, true, null);
        var frame = new RadialCoordinateFrame(new(100, 100), 144, 144, 8);
        int calls = 0;
        var host = new RadialHostSession(_ => true, layout => new(
            () => new(4, 10, true), _ => Task.FromResult<ButtonData?>(data),
            (_, _) => { calls++; return Task.FromResult(true); }));
        Assert.True(host.Arm(config, false));
        Assert.Equal(RadialStatus.Tracking, host.Begin(new(InputEdge.Down, config.TriggerKey, frame.PhysicalOrigin, 10), frame, ctx, false).Update.Status);
        var result = host.Route(new(InputEdge.Up, config.TriggerKey, new(100, -275), 20), ctx, 4, 8, false).Update;
        Assert.Equal(16, result.SlotIndex);
        Assert.True(await host.CommitAsync(result));
        Assert.False(await host.CommitAsync(result));
        Assert.Equal(1, calls);
    }
}