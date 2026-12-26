using Shortpad.Contracts.Models;
using System.Security.Cryptography;
using System.Text.Json;

namespace Shortpad.Services.Radial;

internal static class RadialLayoutResolver
{
    // The caller selects the scene using the existing foreground scene rules.
    internal static RadialLayout Resolve(long revision, long windowIdentity, IReadOnlyList<RadialActionRef?> global,
        IReadOnlyList<RadialSlot>? scene, Func<RadialActionRef, bool> isValid)
    {
        if (global.Count != 8 || scene != null && scene.Count != 8) throw new ArgumentException("需要八个方向");
        var slots = new RadialActionRef?[8];
        for (int i = 0; i < 8; i++)
        {
            var slot = scene?[i];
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
