using System.Security.Cryptography;

namespace Shortpad.Contracts.Mcp;

public sealed record McpActionSnapshot(ActionInfo Info, string Fingerprint, bool Allowed, string? Description = null);

// 句柄仅属于当前服务实例并会过期，不暴露数据库标识符。
public sealed class McpSearchSession(
    Func<IReadOnlyList<McpActionSnapshot>> list,
    Func<int, string, McpActionSnapshot?> read,
    Func<McpActionSnapshot, CancellationToken, Task<McpCommandResult>> execute,
    Func<long>? clock = null,
    Func<string, IReadOnlyList<McpActionSnapshot>>? searchList = null,
    Func<string, CancellationToken, IEnumerable<McpActionSnapshot>>? orderedCandidates = null,
    Func<string, string, int?>? score = null) : IMcpSearchSession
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
        if (words.Length > 1 && words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase))) return 3;
        string initials = string.Concat(title.Split([' ', '-', '_', '.', '/', '\\', '(', ')'],
            StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsAsciiLetter(w[0])).Select(w => w[0]));
        return initials.Length > 1 && initials.Equals(query, StringComparison.OrdinalIgnoreCase) ? 10 : -1;
    }

    public IReadOnlyList<McpSearchItem> Search(string query, int limit = 8) => Search(query, limit, default);

    public IReadOnlyList<McpSearchItem> Search(string query, int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(query)) return Array.Empty<McpSearchItem>();
        query = query.Trim();
        int Score(string title) => score is null ? MatchScore(title, query) : score(title, query) ?? -1;
        int maximum = Math.Clamp(limit, 1, 50);
        var matches = orderedCandidates is not null
            ? orderedCandidates(query, token).Where(s => { token.ThrowIfCancellationRequested(); return s.Allowed; })
                .Take(maximum).ToArray()
            : (searchList?.Invoke(query) ?? list()).Where(s => s.Allowed)
                .Select(s => { token.ThrowIfCancellationRequested(); return (Snapshot: s, Score: Score(s.Info.Name)); })
                .Where(x => x.Score >= 0).OrderBy(x => x.Score)
                .ThenBy(x => x.Snapshot.Info.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(x => x.Snapshot.Info.TableName, StringComparer.Ordinal)
                .ThenBy(x => x.Snapshot.Info.ButtonId).Take(maximum).Select(x => x.Snapshot).ToArray();
        token.ThrowIfCancellationRequested();
        lock (gate)
        {
            long now = Now;
            foreach (var key in handles.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToArray())
                handles.Remove(key);
            foreach (var key in handles.OrderBy(p => p.Value.Expires)
                .Take(Math.Max(0, handles.Count + matches.Length - 2048)).Select(p => p.Key).ToArray()) handles.Remove(key);
            return matches.Select(snapshot =>
            {
                string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
                handles.Add(id, (snapshot, now + LifetimeMs));
                return new McpSearchItem(id, snapshot.Info.Name, snapshot.Info.ActionType.ToString(), true,
                    BoundDescription(snapshot.Description));
            }).ToArray();
        }
    }

    // 这里只提供用户填写的描述，绝不能从动作参数派生。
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
