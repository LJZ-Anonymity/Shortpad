using System.Windows.Threading;
using Shortpad.Database.Core;
using Shortpad.Managers;
using Shortpad.Input;

namespace Shortpad.Services.Radial;

// Created only by an opted-in host after it has captured a valid foreground/layout snapshot.
internal static class RadialWindowsActions
{
    internal static RadialCommitGate CreateGate(RadialLayout layout, IWindowContextSource windows,
        Func<RadialActionRef, bool> permitted, Dispatcher dispatcher) =>
        CreateGate(layout, () =>
        {
            var snapshot = windows.Read();
            return new(snapshot.Revision, snapshot.WindowIdentity, snapshot.Allowed);
        }, permitted, dispatcher);

    internal static RadialCommitGate CreateGate(RadialLayout layout, Func<RadialExecutionContext> current,
        Func<RadialActionRef, bool> permitted, Dispatcher dispatcher)
    {
        return new(current, action => Task.Run(() =>
        {
            if (!permitted(action)) return null;
            using var db = new ButtonDatabase();
            return db.GetButtonDataByID(action.ButtonId, action.Table);
        }), async (data, table) =>
        {
            return await dispatcher.InvokeAsync(async () =>
            {
                var state = current();
                var reference = layout.Slots.FirstOrDefault(a => a != null && a.Table == table &&
                    a.ButtonId == data.ButtonID && a.Fingerprint == RadialLayoutResolver.Fingerprint(data));
                if (!state.Allowed || state.Revision != layout.Revision || state.WindowIdentity != layout.WindowIdentity ||
                    reference == null || !permitted(reference)) return false;
                using var db = new ButtonDatabase();
                var fresh = db.GetButtonDataByID(data.ButtonID, table);
                if (fresh == null || RadialLayoutResolver.Fingerprint(fresh) != reference.Fingerprint) return false;
                using var manager = new ActionManager();
                await manager.DoActionAsync(fresh, table);
                return true;
            }).Task.Unwrap();
        });
    }
}
