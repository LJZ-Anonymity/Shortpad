using System.Security.Cryptography;
using Shortpad.Contracts.Models;
using System.Text.Json;
using Shortpad.Input;

namespace Shortpad.Services.Radial;

internal static class RadialLayoutResolver
{
    // A missing scene override becomes disabled so it cannot inherit a different action.
    internal static RadialConfiguration RemoveInvalid(RadialConfiguration config, Func<RadialActionRef, bool> valid)
    {
        bool changed = false;
        var global = config.Global.Select(action =>
        {
            if (action == null || valid(action)) return action;
            changed = true;
            return null;
        }).ToArray();
        var scenes = config.Scenes.ToDictionary(p => p.Key, p => p.Value.Select(slot =>
        {
            if (slot.Mode != RadialSlotMode.Action || slot.Action == null || valid(slot.Action)) return slot;
            changed = true;
            return new RadialSlot(RadialSlotMode.Disabled);
        }).ToArray(), StringComparer.OrdinalIgnoreCase);
        return changed ? config with { Global = global, Scenes = scenes } : config;
    }

    // The caller selects the scene using the existing foreground scene rules.
    internal static RadialLayout Resolve(long revision, long windowIdentity, IReadOnlyList<RadialActionRef?> global,
        IReadOnlyList<RadialSlot>? scene, Func<RadialActionRef, bool> isValid, IReadOnlyList<RadialSlot>? common = null)
    {
        if ((global.Count != RadialGeometry.Directions && global.Count != RadialGeometry.SlotCount) ||
            scene != null && scene.Count != global.Count || common != null && common.Count != global.Count) throw new ArgumentException("轮盘槽位数量无效");
        var slots = new RadialActionRef?[global.Count];
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = scene?[i];
            if (slot == null || slot.Mode == RadialSlotMode.Inherit) slot = common?[i];
            var action = slot?.Mode switch
            {
                null or RadialSlotMode.Inherit => global[i],
                RadialSlotMode.Action => slot.Action,
                _ => null
            };
            slots[i] = action != null && isValid(action) ? action : null;
        }
        return new(revision, windowIdentity, Array.AsReadOnly(slots));
    }

    internal static string Fingerprint(ButtonData data)
    {
        // Usage counters do not change the action identity.
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            data.ActionUid, data.ButtonID, data.Title, data.Location, data.ImagePath, data.Data1, data.Data2,
            data.Data3, data.Description, data.CreateTime, data.LatestEditTime, data.ActionType
        });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
}
