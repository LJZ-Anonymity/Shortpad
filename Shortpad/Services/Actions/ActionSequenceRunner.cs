using System.Text.Json;
using Shortpad.Contracts.Models;

namespace Shortpad.Services.Actions;

internal static class ActionSequenceFormat
{
    internal static string Encode(IEnumerable<string> ids)
    {
        var values = ids.ToArray();
        if (values.Length is < 1 or > 100 || values.Any(id => !Guid.TryParseExact(id, "N", out _)))
            throw new ArgumentException("请选择 1 至 100 个有效动作。");
        return JsonSerializer.Serialize(values);
    }

    internal static string[] Decode(string? value)
    {
        var ids = JsonSerializer.Deserialize<string[]>(value ?? "") ?? [];
        _ = Encode(ids);
        return ids;
    }
}

internal sealed record SequenceAction(ButtonData Data, string Table);

// Resolve every step immediately before dispatch. A sequence never grants a child permission.
internal sealed class ActionSequenceRunner(Func<string, SequenceAction?> resolve,
    Func<SequenceAction, CancellationToken, Task<bool>> dispatch)
{
    internal async Task<bool> RunAsync(ButtonData root, CancellationToken token)
    {
        var active = new HashSet<string>(StringComparer.Ordinal);
        int count = 0;
        async Task<bool> Run(ButtonData sequence, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (depth > 8 || string.IsNullOrWhiteSpace(sequence.ActionUid) || !active.Add(sequence.ActionUid)) return false;
            try
            {
                foreach (string id in ActionSequenceFormat.Decode(sequence.Location))
                {
                    token.ThrowIfCancellationRequested();
                    if (++count > 100 || resolve(id) is not { } child || child.Data.ActionUid != id) return false;
                    if (child.Data.ActionType == ActionType.ActionSequence)
                    {
                        if (!await Run(child.Data, depth + 1)) return false;
                    }
                    else if (!await dispatch(child, token)) return false;
                }
                return true;
            }
            finally { active.Remove(sequence.ActionUid); }
        }
        return await Run(root, 0);
    }
}
