using System.Collections.ObjectModel;
using System.Windows;
using Shortpad.Contracts.Models;

namespace Shortpad.Services.Mcp;

    /// <summary>
    /// MCP 权限状态的进程内快照：动作类型白名单、用户授权指纹和立即排除项。
    /// 所有读写都由 <see cref="PermissionLock"/> 保护，策略未就绪时按拒绝处理。
    /// </summary>
    internal static class McpRuntimeState
    {
        // 权限集合会被 MCP 服务线程和设置界面同时访问，统一用此锁串行化。
        private static readonly object PermissionLock = new();
        private static HashSet<ActionType> _allowed = new();
        private static Dictionary<string, string> _grants = new(StringComparer.Ordinal);
        private static HashSet<string> _excluded = new(StringComparer.Ordinal);
        private static bool _policyReady;

        internal static void SetPolicy(HashSet<string> excluded)
        {
            lock (PermissionLock) { _excluded = new(excluded, StringComparer.Ordinal); _policyReady = true; }
        }

        internal static void DisablePolicy()
        {
            // 策略被禁用时必须失效，不能继续沿用旧白名单或旧排除项。
            lock (PermissionLock) { _policyReady = false; _excluded.Clear(); }
        }

        internal static bool IsExcluded(string uid)
        {
            // 策略未加载时 fail-closed；空 uid 也无法建立可信授权。
            lock (PermissionLock) return !_policyReady || string.IsNullOrWhiteSpace(uid) || _excluded.Contains(uid);
        }
        internal static void ExcludeImmediately(string uid)
        {
            lock (PermissionLock) _excluded.Add(uid);
        }

        internal static void SetGrants(Dictionary<string, string> grants)
        {
            lock (PermissionLock) _grants = new(grants, StringComparer.Ordinal);
        }

        internal static void Revoke(string uid)
        {
            lock (PermissionLock) _grants.Remove(uid);
        }

        internal static bool HasGrant(string uid, string fingerprint)
        {
            // 授权与内容指纹绑定：同 uid 的动作被修改后指纹变化，旧授权自动失效。
            lock (PermissionLock) return !string.IsNullOrWhiteSpace(uid) && !string.IsNullOrWhiteSpace(fingerprint) &&
                _grants.TryGetValue(uid, out var allowed) && allowed == fingerprint;
        }

        internal static string? GetGrantedPluginId(string uid)
        {
            lock (PermissionLock)
            {
                if (!_grants.TryGetValue(uid, out var value)) return null;
                // 插件动作的授权值为 plugin|插件 ID|版本|哈希，只有四段才视为有效。
                var parts = value.Split('|');
                return parts.Length == 4 && parts[0] == "plugin" ? parts[1] : null;
            }
        }

        internal static bool IsAllowed(ButtonData data) => data.ActionType is { } type &&
            McpActionConsent.IsSupported(type) && IsAllowed(type) &&
            !IsExcluded(data.ActionUid) && (type != ActionType.LoadPlugin ||
                HasGrant(data.ActionUid, McpActionConsent.Fingerprint(data)));

        internal static bool IsAllowed(ButtonData data, McpVerifiedPlugin? plugin) => data.ActionType is { } type &&
            McpActionConsent.IsSupported(type) && IsAllowed(type) && !IsExcluded(data.ActionUid) &&
            (type != ActionType.LoadPlugin || HasGrant(data.ActionUid, McpActionConsent.Fingerprint(data, plugin)));

        public static ObservableCollection<McpCallLogItem> RecentCallLogs { get; } = new();

        public static void SetAllowed(IEnumerable<ActionType> allowed)
        {
            lock (PermissionLock)
            {
                _allowed = new HashSet<ActionType>(allowed);
            }
        }

        public static bool IsAllowed(ActionType actionType)
        {
            lock (PermissionLock)
            {
                return _policyReady && _allowed.Contains(actionType);
            }
        }

        /// <summary>从任意线程追加调用日志；集合只允许在 UI 线程上修改。</summary>
        public static void AddLog(string actionName, string status, string detail)
        {
            var item = new McpCallLogItem
            {
                Timestamp = DateTime.Now.ToString("HH:mm:ss"),
                ActionName = actionName,
                Status = status,
                Detail = detail
            };

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;

            if (dispatcher.CheckAccess())
                InsertLog(item);
            else
                dispatcher.BeginInvoke(() => InsertLog(item));
        }

        private static void InsertLog(McpCallLogItem item)
        {
            // 最新的排在最前，仅保留最近 100 条，避免长期运行后 UI 集合无限增长。
            RecentCallLogs.Insert(0, item);
            while (RecentCallLogs.Count > 100)
            {
                RecentCallLogs.RemoveAt(RecentCallLogs.Count - 1);
            }
        }
    }

    public class McpCallLogItem
    {
        public string Timestamp { get; set; } = string.Empty;
        public string ActionName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
    }
