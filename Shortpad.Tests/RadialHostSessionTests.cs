using Shortpad.Contracts.Models;
using Shortpad.Services.Radial;
using Shortpad.Input;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

public sealed class RadialHostSessionTests
{
    private static ButtonData Data() => new() { ButtonID = 7, Title = "Probe", ActionType = ActionType.OpenFile, Data1 = "test" };
    private static RadialConfiguration Config(ButtonData data)
    {
        var config = RadialConfiguration.Default() with { Enabled = true, TriggerKey = 42, Revision = 4 };
        config.Global[0] = new("common", data.ButtonID, RadialLayoutResolver.Fingerprint(data), data.Title);
        return config;
    }

    [Fact]
    public void Store_RoundTripsAndRejectsStaleOrInvalidWrites()
    {
        string dir = Path.Combine(Path.GetTempPath(), "shortpad-radial-test-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "radial.json");
        try
        {
            var store = new RadialConfigurationStore(path);
            var initial = store.Load();
            Assert.False(initial.Configuration.Enabled);
            Assert.Null(initial.ETag);
            var config = Config(Data());
            var slots = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), RadialGeometry.SlotCount).ToArray();
            slots[0] = new(RadialSlotMode.Disabled);
            config.Scenes.Add("editor", slots);
            var saved = store.Save(config, initial.ETag);
            Assert.Equal(1, saved.Configuration.Revision);
            var loaded = store.Load();
            Assert.Equal(saved.ETag, loaded.ETag);
            Assert.Equal(RadialSlotMode.Disabled, loaded.Configuration.Scenes["editor"][0].Mode);
            Assert.Throws<InvalidOperationException>(() => store.Save(config, initial.ETag));
            Assert.Throws<InvalidDataException>(() => store.Save(config with { Global = [] }, loaded.ETag));
            File.WriteAllText(path, "{broken");
            Assert.ThrowsAny<Exception>(() => store.Save(config, loaded.ETag));
            Assert.Equal("{broken", File.ReadAllText(path));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void Coordinates_UseOriginDpiAcrossMonitorsAndRejectInvalidValues()
    {
        var frame = new RadialCoordinateFrame(new(-1920, -100), 144, 192, 3);
        Assert.True(frame.TryRelativeDip(new(-1770, -60), out var delta));
        Assert.Equal(new RadialPoint(100, 20), delta);
        Assert.False((frame with { DpiX = 0 }).TryRelativeDip(default, out _));
        Assert.False(frame.TryRelativeDip(new(double.NaN, 0), out _));
        Assert.False((frame with { DpiX = double.Epsilon }).TryRelativeDip(new(0, 0), out _));
    }

    [Fact]
    public async Task Host_RequiresExplicitArmAndRejectsChangedContext()
    {
        var data = Data();
        var config = Config(data);
        var window = new WindowContextSnapshot(9, 2, true, "editor");
        var frame = new RadialCoordinateFrame(new(-200, 30), 144, 144, 8);
        var down = new RoutedInput(InputEdge.Down, 42, frame.PhysicalOrigin, 10);
        int executions = 0;
        var host = new RadialHostSession(_ => true, layout => new RadialCommitGate(
            () => new(layout.Revision, window.WindowIdentity, window.Allowed),
            _ => Task.FromResult<ButtonData?>(data),
            (_, _) => { executions++; return Task.FromResult(true); }));
        Assert.True(host.Begin(down, frame, window, false).ForwardToLegacy);
        Assert.False(host.Arm(config, true));
        Assert.True(host.Arm(config, false));
        Assert.Equal(RadialStatus.Tracking, host.Begin(down, frame, window, false).Update.Status);
        var release = host.Route(new(InputEdge.Up, 42, new(-200, -30), 20), window, 4, 8, false);
        Assert.Equal(RadialStatus.Committed, release.Update.Status);
        Assert.True(await host.CommitAsync(release.Update));
        Assert.False(await host.CommitAsync(release.Update));
        Assert.Equal(1, executions);

        foreach (string change in new[] { "window", "scene", "revision", "topology", "conflict" })
        {
            Assert.Equal(RadialStatus.Tracking, host.Begin(down, frame, window, false).Update.Status);
            var current = change switch
            {
                "window" => window with { WindowIdentity = 10 },
                "scene" => window with { Scene = "other" },
                _ => window
            };
            var result = host.Route(new(InputEdge.Up, 42, new(-200, -30), 20), current,
                change == "revision" ? 5 : 4, change == "topology" ? 9 : 8, change == "conflict");
            Assert.Equal(RadialStatus.Cancelled, result.Update.Status);
            Assert.False(await host.CommitAsync(result.Update));
        }
        Assert.Equal(1, executions);
    }

    [Fact]
    public void Disarm_KeepsReleasePairedAndIgnoresOtherKeys()
    {
        var config = Config(Data());
        var window = new WindowContextSnapshot(9, 2, true, null);
        var frame = new RadialCoordinateFrame(default, 96, 96, 1);
        var host = new RadialHostSession(_ => true, _ => new RadialCommitGate(
            () => new(4, 9, true), _ => Task.FromResult<ButtonData?>(null), (_, _) => Task.FromResult(false)));
        Assert.True(host.Arm(config, false));
        host.Begin(new(InputEdge.Down, 42, default, 1), frame, window, false);
        host.Disarm();
        Assert.True(host.Route(new(InputEdge.Up, 99, default, 2), window, 4, 1, false).ForwardToLegacy);
        var up = host.Route(new(InputEdge.Up, 42, new(0, -30), 3), window, 4, 1, false);
        Assert.True(up.SuppressPhysical);
        Assert.Equal(RadialStatus.Cancelled, up.Update.Status);
        Assert.True(host.Begin(new(InputEdge.Down, 42, default, 4), frame, window, false).ForwardToLegacy);
    }
}
