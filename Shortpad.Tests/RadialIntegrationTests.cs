using SharpHook.Data;
using Shortpad.Contracts.Models;
using Shortpad.Input;
using Shortpad.Services.Radial;
using Xunit;

namespace Shortpad.Tests;

public sealed class RadialIntegrationTests
{
    [Fact]
    public void TriggerKeys_AreRestrictedToIndependentFunctionKeys()
    {
        for (int vk = 0x7C; vk <= 0x87; vk++)
        {
            Assert.True(RadialInputHost.IsTrigger(vk));
            Assert.Equal(Enum.Parse<KeyCode>("VcF" + (vk - 0x70 + 1)), RadialInputHost.ToHookKey(vk));
        }
        foreach (int vk in new[] { 0, 0x11, 0x70, 0x7B, 0x88, 0xA2 })
            Assert.False(RadialInputHost.IsTrigger(vk));
    }

    [Fact]
    public async Task SceneOverride_CancelAndReleaseNeverDispatch()
    {
        var data = new ButtonData { ButtonID = 1, Title = "测试", ActionType = ActionType.OpenFile };
        var action = new RadialActionRef("page", 1, RadialLayoutResolver.Fingerprint(data), data.Title);
        var config = RadialConfiguration.Default() with { Enabled = true, TriggerKey = 0x7C, Revision = 1 };
        config.Global[0] = action;
        var slots = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), 8).ToArray();
        slots[0] = new(RadialSlotMode.Disabled);
        config.Scenes["editor"] = slots;
        int dispatched = 0;
        var window = new WindowContextSnapshot(10, 1, true, "editor");
        var frame = new RadialCoordinateFrame(default, 96, 96, 1);
        var host = new RadialHostSession(_ => true, layout => new(
            () => new(1, 10, true), _ => Task.FromResult<ButtonData?>(data),
            (_, _) => { dispatched++; return Task.FromResult(true); }));
        Assert.True(host.Arm(config, false));
        Assert.NotEqual(RadialStatus.Tracking, host.Begin(new(InputEdge.Down, 0x7C, default, 1), frame, window, false).Update.Status);

        window = window with { Scene = "other" };
        Assert.Equal(RadialStatus.Tracking, host.Begin(new(InputEdge.Down, 0x7C, default, 2), frame, window, false).Update.Status);
        Assert.Equal(RadialStatus.Cancelled, host.Route(new(InputEdge.Cancel, 0, default, 3), window, 1, 1, false).Update.Status);
        var release = host.Route(new(InputEdge.Up, 0x7C, new(0, -50), 4), window, 1, 1, false);
        Assert.False(await host.CommitAsync(release.Update));
        Assert.Equal(0, dispatched);
    }
}
