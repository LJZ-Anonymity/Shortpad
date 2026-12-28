using Shortpad.Contracts.Models;
using Shortpad.Services.Radial;
using Xunit;

namespace Shortpad.Tests;

public sealed class RadialActionCatalogTests
{
    private static ButtonData Action(string uid, int position = 11) => new()
    {
        ActionUid = uid, ButtonID = position, Title = "测试", Location = "example",
        ActionType = ActionType.OpenFile
    };

    [Fact]
    public void MoveAndEditKeepBindingButCopyDoesNot()
    {
        string uid = Guid.NewGuid().ToString("N");
        var original = Action(uid);
        var binding = RadialActionCatalog.Create("common", original);
        var moved = Action(uid, 122);
        moved.Title = "改名";
        var copy = Action(Guid.NewGuid().ToString("N"), 123);
        var catalog = new RadialActionCatalog([(moved, "scene"), (copy, "scene")]);
        var resolved = catalog.Resolve(binding);
        Assert.NotNull(resolved);
        Assert.Equal("scene", resolved.Table);
        Assert.Equal(122, resolved.ButtonId);
        Assert.Equal(binding, resolved);
        Assert.NotEqual(binding, catalog.Resolve(RadialActionCatalog.Create("scene", copy)));
        Assert.Null(new RadialActionCatalog([(copy, "scene")]).Resolve(binding));
    }

    [Fact]
    public void LegacyRequiresExactSnapshotAndDuplicateIdsAreRejected()
    {
        string uid = Guid.NewGuid().ToString("N");
        var data = Action(uid);
        var old = new RadialActionRef("common", data.ButtonID, RadialLayoutResolver.Fingerprint(data), data.Title);
        var catalog = new RadialActionCatalog([(data, "common")]);
        Assert.Equal(uid, catalog.Resolve(old)?.ActionUid);
        Assert.Null(new RadialActionCatalog([(Action(uid, 12), "common")]).Resolve(old));
        Assert.Null(new RadialActionCatalog([(data, "common"), (Action(uid, 12), "other")])
            .Resolve(RadialActionCatalog.Create("common", data)));
    }

    [Fact]
    public void ConfigurationResolvesGlobalAndSceneSlotsWithoutChangingModes()
    {
        var data = Action(Guid.NewGuid().ToString("N"));
        var legacy = new RadialActionRef("common", data.ButtonID, RadialLayoutResolver.Fingerprint(data), data.Title);
        var config = RadialConfiguration.Default();
        config.Global[0] = legacy;
        var slots = Enumerable.Repeat(new RadialSlot(RadialSlotMode.Inherit), 24).ToArray();
        slots[1] = new(RadialSlotMode.Action, legacy);
        config.Scenes["scene"] = slots;
        var resolved = new RadialActionCatalog([(data, "common")]).Resolve(config);
        Assert.Equal(data.ActionUid, resolved.Global[0]?.ActionUid);
        Assert.Equal(data.ActionUid, resolved.Scenes["scene"][1].Action?.ActionUid);
        Assert.Equal(RadialSlotMode.Inherit, resolved.Scenes["scene"][0].Mode);
        Assert.Null(config.Global[0]?.ActionUid);
    }
}
