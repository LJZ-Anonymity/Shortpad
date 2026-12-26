using System.Collections.ObjectModel;
using System.Windows;
using Shortpad.Contracts.Models;

namespace Shortpad.Services.Mcp;

    internal static class McpRuntimeState
    {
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
            lock (PermissionLock) { _policyReady = false; _excluded.Clear(); }
        }

        internal static bool IsExcluded(string uid)
        {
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
            lock (PermissionLock) return !string.IsNullOrWhiteSpace(uid) && !string.IsNullOrWhiteSpace(fingerprint) &&
                _grants.TryGetValue(uid, out var allowed) && allowed == fingerprint;
        }

        internal static string? GetGrantedPluginId(string uid)
        {
            lock (PermissionLock)
            {
                if (!_grants.TryGetValue(uid, out var value)) return null;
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
