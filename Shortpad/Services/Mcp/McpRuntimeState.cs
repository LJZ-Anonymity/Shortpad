using System.Collections.ObjectModel;
using System.Windows;
using Shortpad.Contracts.Models;

namespace Shortpad.Services.Mcp;

    internal static class McpRuntimeState
    {
        private static readonly object PermissionLock = new();
        private static HashSet<ActionType> _allowed = new();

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
                return _allowed.Contains(actionType);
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
