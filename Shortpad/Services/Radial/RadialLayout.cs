namespace Shortpad.Services.Radial;

internal sealed record RadialActionRef(string Table, int ButtonId, string Fingerprint, string Title)
{
    // The remaining fields describe the last resolved snapshot, including for legacy files.
    public string? ActionUid { get; init; }

    public bool Equals(RadialActionRef? other) => other != null &&
        (!string.IsNullOrEmpty(ActionUid) || !string.IsNullOrEmpty(other.ActionUid)
            ? !string.IsNullOrEmpty(ActionUid) && string.Equals(ActionUid, other.ActionUid, StringComparison.Ordinal)
            : Table == other.Table && ButtonId == other.ButtonId && Fingerprint == other.Fingerprint && Title == other.Title);

    public override int GetHashCode() => !string.IsNullOrEmpty(ActionUid)
        ? StringComparer.Ordinal.GetHashCode(ActionUid)
        : HashCode.Combine(Table, ButtonId, Fingerprint, Title);
}
internal enum RadialSlotMode { Inherit, Disabled, Action }
internal sealed record RadialSlot(RadialSlotMode Mode, RadialActionRef? Action = null);
internal sealed record RadialLayout(long Revision, long WindowIdentity, IReadOnlyList<RadialActionRef?> Slots)
{
    internal uint EnabledMask => Slots.Select((slot, i) => slot == null ? 0u : 1u << i).Aggregate(0u, (a, b) => a | b);
}
