namespace Shortpad.Services.Radial;

internal sealed record RadialActionRef(string Table, int ButtonId, string Fingerprint, string Title);
internal enum RadialSlotMode { Inherit, Disabled, Action }
internal sealed record RadialSlot(RadialSlotMode Mode, RadialActionRef? Action = null);
internal sealed record RadialLayout(long Revision, long WindowIdentity, IReadOnlyList<RadialActionRef?> Slots)
{
    internal uint EnabledMask => Slots.Select((slot, i) => slot == null ? 0u : 1u << i).Aggregate(0u, (a, b) => a | b);
}