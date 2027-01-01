using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Actions.Tests;

public sealed class ActionSelectionResolverTests
{
    private static ButtonData Action(string uid, int slot = 1, string location = "original") => new()
    {
        ActionUid = uid, ButtonID = slot, Title = "动作", Location = location, ActionType = ActionType.OpenFile,
        CreateTime = new DateTime(2026, 1, 1), LatestEditTime = new DateTime(2026, 1, 1).AddMinutes(slot)
    };

    [Fact]
    public void MovedActionIsResolvedByIdentityInsteadOfOldSlot()
    {
        string uid = Guid.NewGuid().ToString("N");
        var selected = Action(uid);
        var moved = Action(uid, 8);
        var replacement = Action(Guid.NewGuid().ToString("N"));
        var index = new ActionIdentityIndex([(replacement, "old"), (moved, "new")]);
        var result = ActionSelectionResolver.Resolve(selected, "old", index,
            (slot, table) => (slot, table) == (8, "new") ? moved : replacement);
        Assert.NotNull(result);
        Assert.Same(moved, result.Value.Data);
        Assert.Equal("new", result.Value.Table);
    }

    [Fact]
    public void ChangedDeletedOrDuplicateActionsAreRejected()
    {
        string uid = Guid.NewGuid().ToString("N");
        var selected = Action(uid);
        var edited = Action(uid, location: "changed");
        var index = new ActionIdentityIndex([(edited, "table")]);
        Assert.Null(ActionSelectionResolver.Resolve(selected, "table", index, (_, _) => edited));
        Assert.Null(ActionSelectionResolver.Resolve(selected, "table", new ActionIdentityIndex([]), (_, _) => selected));
        var duplicate = new ActionIdentityIndex([(selected, "a"), (edited, "b")]);
        Assert.Null(ActionSelectionResolver.Resolve(selected, "a", duplicate, (_, _) => selected));
    }

    [Fact]
    public void LegacySelectionRequiresUnchangedSlotAndTimestamp()
    {
        var selected = Action("");
        var changed = Action("", 2);
        Assert.Null(ActionSelectionResolver.Resolve(selected, "table", new ActionIdentityIndex([]), (_, _) => changed));
        Assert.NotNull(ActionSelectionResolver.Resolve(selected, "table", new ActionIdentityIndex([]), (_, _) => selected));
    }
}
