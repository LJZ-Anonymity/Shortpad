using Shortpad.Contracts.Models;
using Shortpad.Input;

namespace Shortpad.Services.Radial;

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
                update.SlotIndex < 0 || update.SlotIndex >= (layout?.Slots.Count ?? 0)) return false;
            snapshot = layout;
            acceptedGeneration = generation;
            activeToken = 0;
            layout = null;
        }
        if (snapshot == null || snapshot.Slots[update.SlotIndex] is not { } action) return false;
        bool Matches()
        {
            var state = current();
            return state.Allowed && state.Revision == snapshot.Revision && state.WindowIdentity == snapshot.WindowIdentity;
        }
        if (!Matches()) return false;
        var data = await lookup(action);
        if (data == null || data.ButtonID != action.ButtonId || data.ActionType == null ||
            (!string.IsNullOrEmpty(action.ActionUid) && data.ActionUid != action.ActionUid) ||
            RadialLayoutResolver.Fingerprint(data) != action.Fingerprint || !Matches()) return false;
        lock (gate) if (generation != acceptedGeneration) return false;
        return await execute(data, action.Table);
    }
}
