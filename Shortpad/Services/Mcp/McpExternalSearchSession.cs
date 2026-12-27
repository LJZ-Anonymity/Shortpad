using System.Security.Cryptography;
using Shortpad.Contracts.Mcp;
using Shortpad.Search;

namespace Shortpad.Services.Mcp;

internal enum McpExternalKind { Application, Window }

// Key and Identity stay on the server. Window identity must include process creation identity,
// not just a reusable HWND/PID. The dispatcher must recheck identity immediately before acting.
internal sealed record McpExternalTarget(McpExternalKind Kind, string Key, string Identity, string Name,
    string? Alias = null, string? DiscoveryIdentity = null);

// Discovery and execution are independently enabled; execution still rechecks target identity.
internal sealed class McpExternalSearchSession(
    Func<bool> isLoopback,
    Func<McpExternalKind, bool> scopeEnabled,
    Func<McpExternalKind, CancellationToken, IReadOnlyList<McpExternalTarget>> list,
    Func<McpExternalKind, string, McpExternalTarget?> read,
    Func<McpExternalTarget, bool, bool> authorized,
    Func<McpExternalTarget, CancellationToken, Task<bool>> dispatch,
    Func<long>? clock = null,
    Func<McpExternalKind, string, McpExternalTarget?>? searchRead = null)
{
    private readonly object gate = new();
    private readonly Dictionary<string, (McpExternalTarget Target, long Expires)> handles = new();
    private long Now => clock?.Invoke() ?? Environment.TickCount64;
    internal const string Prefix = "ext_";

    internal IReadOnlyList<McpSearchItem> Search(ScopedSearchQuery query, int limit, CancellationToken token = default)
    {
        McpExternalKind? kind = query.Scope switch
        {
            SearchScope.Applications => McpExternalKind.Application,
            SearchScope.Windows => McpExternalKind.Window,
            _ => null
        };
        if (kind is null || string.IsNullOrWhiteSpace(query.Text) || token.IsCancellationRequested ||
            !isLoopback() || !scopeEnabled(kind.Value)) return [];

        var matches = list(kind.Value, token)
            .Where(t => t.Kind == kind && !string.IsNullOrEmpty(t.Key) && !string.IsNullOrEmpty(t.Identity) && authorized(t, false))
            .Select(t => (Target: t, Score: SearchMatcher.Score(t.Name, query.Text, t.Alias is null ? null : [t.Alias])))
            .Where(x => x.Score.HasValue).OrderBy(x => x.Score).ThenBy(x => x.Target.Name, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(limit, 1, 50)).ToArray();
        if (token.IsCancellationRequested || !isLoopback() || !scopeEnabled(kind.Value)) return [];

        var resolved = matches.Select(x =>
        {
            bool executable = authorized(x.Target, true);
            var target = executable ? (searchRead ?? read)(x.Target.Kind, x.Target.Key) : null;
            // Application listings carry only the indexed key. Resolve the
            // current verified identity before issuing an executable handle.
            bool sameTarget = target is not null && target.Kind == x.Target.Kind && target.Key == x.Target.Key &&
                (target.Identity == x.Target.Identity ||
                 x.Target.Kind == McpExternalKind.Window && x.Target.DiscoveryIdentity is not null &&
                 target.DiscoveryIdentity == x.Target.DiscoveryIdentity ||
                 x.Target.Kind == McpExternalKind.Application && x.Target.Identity == x.Target.Key);
            return (Target: sameTarget ? target! : x.Target, Executable: executable && sameTarget && authorized(target!, true));
        }).ToArray();
        if (token.IsCancellationRequested || !isLoopback() || !scopeEnabled(kind.Value)) return [];
        lock (gate)
        {
            long now = Now;
            foreach (var key in handles.Where(x => x.Value.Expires <= now).Select(x => x.Key).ToArray()) handles.Remove(key);
            if (handles.Count + resolved.Length > 512) handles.Clear();
            return resolved.Where(x => authorized(x.Target, false)).Select(x =>
            {
                bool executable = x.Executable;
                string id = "";
                if (executable)
                {
                    id = Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
                    handles.Add(id, (x.Target, now + 30_000));
                }
                return new McpSearchItem(id, x.Target.Name, x.Target.Kind.ToString(), executable);
            }).ToArray();
        }
    }

    internal async Task<McpCommandResult> Run(string id, CancellationToken token)
    {
        if (token.IsCancellationRequested) return new("failed", "cancelled", "请求已取消。");
        if (!isLoopback()) return new("failed", "forbidden", "仅允许本机访问。");
        if (string.IsNullOrEmpty(id)) return new("failed", "invalid_id", "请重新搜索。");
        (McpExternalTarget Target, long Expires) entry;
        lock (gate)
        {
            if (!handles.TryGetValue(id, out entry)) return new("failed", "invalid_id", "请重新搜索。");
            if (entry.Expires <= Now) { handles.Remove(id); return new("failed", "expired", "请重新搜索。"); }
        }
        try
        {
            var target = entry.Target;
            if (!scopeEnabled(target.Kind) || !authorized(target, false) || !authorized(target, true))
                return new("failed", "forbidden", "权限已撤回。");
            var current = read(target.Kind, target.Key);
            if (current is null || current.Kind != target.Kind || current.Key != target.Key || current.Identity != target.Identity)
                return new("failed", "stale", "目标已改变或消失，请重新搜索。");
            if (!isLoopback() || !scopeEnabled(current.Kind) || !authorized(current, false) || !authorized(current, true))
                return new("failed", "forbidden", "权限已撤回。");
            token.ThrowIfCancellationRequested();
            return await dispatch(current, token)
                ? new("triggered", "ok", "已触发。") : new("failed", "execution_failed", "目标未能执行。");
        }
        catch (OperationCanceledException) { return new("failed", "cancelled", "请求已取消。"); }
        catch (Exception) { return new("failed", "execution_failed", "目标处理失败。"); }
    }
}
