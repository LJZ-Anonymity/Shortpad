using System.Security.Cryptography;

namespace Shortpad.Contracts.Mcp;

public sealed record McpActionSnapshot(ActionInfo Info, string Fingerprint, bool Allowed, string? Description = null);

// Handles are local to this service instance and expire without exposing database identifiers.
public sealed class McpSearchSession(
    Func<IReadOnlyList<McpActionSnapshot>> list,
    Func<int, string, McpActionSnapshot?> read,
    Func<McpActionSnapshot, CancellationToken, Task<McpCommandResult>> execute,
    Func<long>? clock = null,
    Func<string, IReadOnlyList<McpActionSnapshot>>? searchList = null) : IMcpSearchSession
{
    private readonly Dictionary<string, (McpActionSnapshot Snapshot, long Expires)> handles = new();
    private readonly object gate = new();
    private const long LifetimeMs = 300_000;
    private long Now => clock?.Invoke() ?? Environment.TickCount64;

    public static int MatchScore(string title, string query)
    {
        if (title.Equals(query, StringComparison.OrdinalIgnoreCase)) return 0;
        if (title.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 1;
        if (title.Contains(query, StringComparison.OrdinalIgnoreCase)) return 2;
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 1 && words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase)) ? 3 : -1;
    }

    public IReadOnlyList<McpSearchItem> Search(string query, int limit = 8)
    {
        if (string.IsNullOrWhiteSpace(query)) return Array.Empty<McpSearchItem>();
        query = query.Trim();
        var matches = (searchList?.Invoke(query) ?? list()).Where(s => s.Allowed)
            .Select(s => (Snapshot: s, Score: MatchScore(s.Info.Name, query)))
            .Where(x => x.Score >= 0).OrderBy(x => x.Score)
            .ThenBy(x => x.Snapshot.Info.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Snapshot.Info.TableName, StringComparer.Ordinal)
            .ThenBy(x => x.Snapshot.Info.ButtonId).Take(Math.Clamp(limit, 1, 50)).ToArray();
        lock (gate)
        {
            long now = Now;
            foreach (var key in handles.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToArray())
                handles.Remove(key);
            if (handles.Count + matches.Length > 2048) handles.Clear();
            return matches.Select(x =>
            {
                string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
                handles.Add(id, (x.Snapshot, now + LifetimeMs));
                return new McpSearchItem(id, x.Snapshot.Info.Name, x.Snapshot.Info.ActionType.ToString(), true,
                    BoundDescription(x.Snapshot.Description));
            }).ToArray();
        }
    }

    // Only the user-written description is supplied here. Never derive it from action parameters.
    public static string? BoundDescription(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        string text = new string(value.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (text.Length == 0) return null;
        if (text.Length > 240) text = text[..(char.IsHighSurrogate(text[239]) ? 239 : 240)];
        return text;
    }

    public async Task<McpCommandResult> Run(string actionId, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested) return new("failed", "cancelled", "请求已取消。");
        (McpActionSnapshot Snapshot, long Expires) entry;
        lock (gate)
        {
            if (string.IsNullOrEmpty(actionId) || !handles.TryGetValue(actionId, out entry))
                return new("failed", "invalid_id", "请重新搜索动作。");
            if (entry.Expires <= Now)
            {
                handles.Remove(actionId);
                return new("failed", "expired", "动作标识已过期，请重新搜索。");
            }
        }
        try
        {
            var current = read(entry.Snapshot.Info.ButtonId, entry.Snapshot.Info.TableName);
            if (current is null)
                return new("failed", "stale", "动作已删除或更改，请重新搜索。");
            if (current.Fingerprint != entry.Snapshot.Fingerprint || current.Info != entry.Snapshot.Info)
                return new("failed", "stale", "动作已删除或更改，请重新搜索。");
            if (!current.Allowed) return new("failed", "forbidden", "动作当前未获准执行。");
            cancellationToken.ThrowIfCancellationRequested();
            return await execute(current, cancellationToken);
        }
        catch (OperationCanceledException) { return new("failed", "cancelled", "请求已取消。"); }
        catch (Exception) { return new("failed", "execution_failed", "动作处理失败。"); }
    }
}
