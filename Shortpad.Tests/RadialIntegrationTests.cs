using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;
using Shortpad.Services.Radial;
using SharpHook.Data;
using Shortpad.Input;
using Xunit;

namespace Shortpad.Tests;

public sealed class RadialIntegrationTests
{
    [Theory]
    [InlineData(96, 24, false)]
    [InlineData(96, 25, true)]
    [InlineData(144, 36, false)]
    [InlineData(144, 37, true)]
    public void ActivationRequiresMovementBeyondTheTransparentCenter(double dpi, double physicalDistance, bool expected)
    {
        var config = RadialConfiguration.Default();
        var frame = new RadialCoordinateFrame(new(100, 100), dpi, dpi, 1);
        Assert.Equal(expected, RadialInputHost.HasMovedOutsideCenter(config, frame, new(100 + physicalDistance, 100)));
    }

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
    public void MouseTriggers_RespectPanelBindingsAndMapPhysicalKeys()
    {
        var panel = new OpenMainWindow();
        foreach (int trigger in new[] { RadialTriggers.Middle, RadialTriggers.Right, RadialTriggers.X1, RadialTriggers.X2 })
        {
            Assert.True(RadialTriggers.IsSupported(trigger));
            Assert.False(RadialTriggers.Conflicts(trigger, panel));
        }
        Assert.Equal(0x04, RadialTriggers.VirtualKey(RadialTriggers.Middle));
        Assert.Equal(0x02, RadialTriggers.VirtualKey(RadialTriggers.Right));
        Assert.Equal(0x05, RadialTriggers.VirtualKey(RadialTriggers.X1));
        Assert.Equal(0x06, RadialTriggers.VirtualKey(RadialTriggers.X2));
        panel.OpenMainWindowByMiddleMouseClickLonger = true;
        panel.OpenMainWindowByRightMouseClick_Move = true;
        panel.OpenMainWindowByX1MouseClick = true;
        panel.OpenMainWindowByX2MouseClick = true;
        Assert.True(RadialTriggers.Conflicts(RadialTriggers.Middle, panel));
        Assert.True(RadialTriggers.Conflicts(RadialTriggers.Right, panel));
        Assert.False(RadialTriggers.Conflicts(RadialTriggers.X1, panel));
        Assert.False(RadialTriggers.Conflicts(RadialTriggers.X2, panel));
        panel.OpenMainWindowByMiddleMouseClickLonger = false;
        panel.OpenMainWindowByCtrl_MiddleMouseClick = true;
        panel.OpenMainWindowByRightMouseClick_Move = false;
        panel.OpenMainWindowByCtrl_RightMouseClick = true;
        Assert.False(RadialTriggers.Conflicts(RadialTriggers.Middle, panel));
        Assert.False(RadialTriggers.Conflicts(RadialTriggers.Right, panel));
    }

    [Fact]
    public void MouseTrigger_ConfigurationIsAccepted()
    {
        var config = RadialConfiguration.Default() with { Enabled = true, TriggerKey = RadialTriggers.Right };
        RadialConfigurationStore.Validate(config);
        Assert.Throws<System.IO.InvalidDataException>(() =>
            RadialConfigurationStore.Validate(config with { TriggerKey = -99 }));
    }

    [Fact]
    public void AppearanceConfiguration_ValidatesAndRoundTrips()
    {
        var config = RadialConfiguration.Default() with { Diameter = 840, FontSize = 16 };
        RadialConfigurationStore.Validate(config);
        var json = System.Text.Json.JsonSerializer.Serialize(config);
        var restored = System.Text.Json.JsonSerializer.Deserialize<RadialConfiguration>(json)!;
        Assert.Equal(840, restored.Diameter);
        Assert.Equal(16, restored.FontSize);
        var legacy = System.Text.Json.JsonSerializer.Deserialize<RadialConfiguration>(
            "{\"Format\":1,\"Revision\":0,\"Enabled\":false,\"TriggerKey\":0,\"Options\":{\"DeadZone\":12,\"MoveThreshold\":20,\"MaxAgeMs\":10000},\"Global\":[null,null,null,null,null,null,null,null],\"Scenes\":{}}")!;
        Assert.Equal(300, legacy.Diameter);
        Assert.Equal(12, legacy.FontSize);
        RadialConfigurationStore.Validate(legacy);
        var upgraded = RadialConfigurationStore.Upgrade(legacy);
        Assert.Equal(740, upgraded.Diameter, 8);
        Assert.Equal(upgraded.Diameter, RadialConfigurationStore.Upgrade(upgraded).Diameter);
        Assert.Throws<System.IO.InvalidDataException>(() => RadialConfigurationStore.Validate(config with { Diameter = double.NaN }));
        Assert.Throws<System.IO.InvalidDataException>(() => RadialConfigurationStore.Validate(config with { FontSize = 25 }));
    }

    [Fact]
    public async Task SceneOverride_CancelAndReleaseNeverDispatch()
    {
        var data = new ButtonData { ButtonID = 1, Title = "测试", ActionType = ActionType.OpenFile };
        var action = new RadialActionRef("page", 1, RadialLayoutResolver.Fingerprint(data), data.Title);
        var config = RadialConfiguration.Default() with { Enabled = true, TriggerKey = 0x7C, Revision = 1 };
        config.Global[0] = action;
        var slots = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), RadialGeometry.SlotCount).ToArray();
        slots[0] = new(RadialSlotMode.Disabled);
        config.Scenes["editor"] = slots;
        int dispatched = 0;
        var window = new WindowContextSnapshot(10, 1, true, "editor");
        var frame = new RadialCoordinateFrame(default, 96, 96, 1);
        var host = new RadialHostSession(_ => true, layout => new(
            () => new(1, 10, true), _ => Task.FromResult<ButtonData?>(data),
            (_, _) => { dispatched++; return Task.FromResult(true); }));
        Assert.True(host.Arm(config, false));
        Assert.Equal(RadialStatus.Tracking, host.Begin(new(InputEdge.Down, 0x7C, default, 1), frame, window, false).Update.Status);
        var emptyRelease = host.Route(new(InputEdge.Up, 0x7C, new(0, -50), 2), window, 1, 1, false);
        Assert.Equal(RadialStatus.Cancelled, emptyRelease.Update.Status);
        Assert.False(await host.CommitAsync(emptyRelease.Update));

        window = window with { Scene = "other" };
        Assert.Equal(RadialStatus.Tracking, host.Begin(new(InputEdge.Down, 0x7C, default, 3), frame, window, false).Update.Status);
        Assert.Equal(RadialStatus.Cancelled, host.Route(new(InputEdge.Cancel, 0, default, 4), window, 1, 1, false).Update.Status);
        var release = host.Route(new(InputEdge.Up, 0x7C, new(0, -50), 5), window, 1, 1, false);
        Assert.False(await host.CommitAsync(release.Update));
        Assert.Equal(0, dispatched);
    }
}
