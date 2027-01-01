using Shortpad.Contracts.Models;

namespace Shortpad.Actions;

public static class ActionSelectionResolver
{
    public static (ButtonData Data, string Table)? Resolve(ButtonData selected, string table,
        ActionIdentityIndex index, Func<int, string, ButtonData?> read)
    {
        int id = selected.ButtonID;
        if (Guid.TryParseExact(selected.ActionUid, "N", out _))
        {
            if (index.Find(selected.ActionUid) is not { } location) return null;
            (id, table) = location;
        }

        var current = read(id, table);
        if (current == null || current.ActionUid != selected.ActionUid ||
            current.Title != selected.Title || current.Location != selected.Location ||
            current.ImagePath != selected.ImagePath || current.Data1 != selected.Data1 ||
            current.Data2 != selected.Data2 || current.Data3 != selected.Data3 ||
            current.Description != selected.Description || current.ActionType != selected.ActionType ||
            current.CreateTime != selected.CreateTime) return null;
        if (!Guid.TryParseExact(selected.ActionUid, "N", out _) && current.LatestEditTime != selected.LatestEditTime)
            return null;
        return (current, table);
    }
}
