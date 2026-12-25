namespace Shortpad.Services.Radial;

internal sealed record RadialActionRef(string Table, int ButtonId, string Fingerprint, string Title);
internal enum RadialSlotMode { Inherit, Disabled, Action }
internal sealed record RadialSlot(RadialSlotMode Mode, RadialActionRef? Action = null);
internal sealed record RadialLayout(long Revision, long WindowIdentity, IReadOnlyList<RadialActionRef?> Slots)
{
    internal byte EnabledMask => (byte)Slots.Select((slot, i) => slot == null ? 0 : 1 << i).Aggregate(0, (a, b) => a | b);
}
