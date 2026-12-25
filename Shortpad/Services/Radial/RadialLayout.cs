using Shortpad.Helpers.Common;
using Shortpad.Contracts.Models;
using System.Security.Cryptography;
using System.Text.Json;

namespace Shortpad.Services.Radial;

internal sealed record RadialActionRef(string Table, int ButtonId, string Fingerprint, string Title);
internal enum RadialSlotMode { Inherit, Disabled, Action }
internal sealed record RadialSlot(RadialSlotMode Mode, RadialActionRef? Action = null);
internal sealed record RadialLayout(long Revision, long WindowIdentity, IReadOnlyList<RadialActionRef?> Slots)
{
    internal byte EnabledMask => (byte)Slots.Select((slot, i) => slot == null ? 0 : 1 << i).Aggregate(0, (a, b) => a | b);
}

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
            data.ButtonID, data.Title, data.Location, data.ImagePath, data.Data1, data.Data2,
            data.Data3, data.Description, data.CreateTime, data.LatestEditTime, data.ActionType
        });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
}

internal sealed record RadialExecutionContext(long Revision, long WindowIdentity, bool Allowed);

// A single gesture can be consumed once. The host supplies current policy, lookup and UI dispatch.
internal sealed class RadialCommitGate(
    Func<RadialExecutionContext> current,
    Func<RadialActionRef, Task<ButtonData?>> lookup,
    Func<ButtonData, string, Task<bool>> execute)
{
    private readonly object gate = new();
    private long activeToken, generation;
    private RadialLayout? layout;

    internal void Begin(long token, RadialLayout snapshot)
    {
        lock (gate)
        {
            generation++;
            activeToken = token;
            layout = snapshot;
        }
    }

    internal void Cancel()
    {
        lock (gate) { generation++; activeToken = 0; layout = null; }
    }

    internal async Task<bool> CommitAsync(RadialUpdate update)
    {
        RadialLayout? snapshot;
        long acceptedGeneration;
        lock (gate)
        {
            if (update.Status != RadialStatus.Committed || update.Token == 0 || update.Token != activeToken ||
                update.Direction is not { } direction || (int)direction is < 0 or > 7) return false;
            snapshot = layout;
            acceptedGeneration = generation;
            activeToken = 0;
            layout = null;
        }
        if (snapshot == null || snapshot.Slots[(int)update.Direction!.Value] is not { } action) return false;
        bool Matches()
        {
            var state = current();
            return state.Allowed && state.Revision == snapshot.Revision && state.WindowIdentity == snapshot.WindowIdentity;
        }
        if (!Matches()) return false;
        var data = await lookup(action);
        if (data == null || data.ButtonID != action.ButtonId || data.ActionType == null ||
            RadialLayoutResolver.Fingerprint(data) != action.Fingerprint || !Matches()) return false;
        lock (gate) if (generation != acceptedGeneration) return false;
        return await execute(data, action.Table);
    }
}
