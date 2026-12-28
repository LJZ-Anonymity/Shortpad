using Shortpad.Contracts.Models;

namespace Shortpad.Services.Radial;

// Resolve legacy position references only when their complete old snapshot still matches.
// Duplicate identities are never resolved to an arbitrary action.
internal sealed class RadialActionCatalog
{
    private readonly Dictionary<string, RadialActionRef> byUid;
    private readonly Dictionary<RadialActionRef, RadialActionRef> legacy;

    internal RadialActionCatalog(IEnumerable<(ButtonData Data, string TableName)> entries)
    {
        var unique = entries.Where(x => x.Data.ActionType != null && Guid.TryParseExact(x.Data.ActionUid, "N", out _))
            .GroupBy(x => x.Data.ActionUid, StringComparer.Ordinal).Where(g => g.Count() == 1)
            .Select(g => g.First()).Select(x => Create(x.TableName, x.Data)).ToArray();
        byUid = unique.ToDictionary(x => x.ActionUid!, StringComparer.Ordinal);
        legacy = unique.ToDictionary(x => new RadialActionRef(x.Table, x.ButtonId, x.Fingerprint, x.Title), x => x);
    }

    internal static RadialActionRef Create(string table, ButtonData data) =>
        new(table, data.ButtonID, RadialLayoutResolver.Fingerprint(data), data.Title) { ActionUid = data.ActionUid };

    internal RadialActionRef? Resolve(RadialActionRef reference) =>
        !string.IsNullOrEmpty(reference.ActionUid)
            ? byUid.GetValueOrDefault(reference.ActionUid)
            : legacy.GetValueOrDefault(reference);

    internal RadialConfiguration Resolve(RadialConfiguration config)
    {
        RadialActionRef? ResolveRef(RadialActionRef? action) => action == null ? null : Resolve(action) ?? action;
        return config with
        {
            Global = config.Global.Select(ResolveRef).ToArray(),
            Scenes = config.Scenes.ToDictionary(p => p.Key, p => p.Value.Select(s =>
                s with { Action = ResolveRef(s.Action) }).ToArray(), StringComparer.OrdinalIgnoreCase)
        };
    }
}
