using System.Runtime.CompilerServices;
using System.Windows;
using Shortpad.Contracts.Models;
using Shortpad.Windows.MainWindows;
using Shortpad.Windows.ToolWindows;

namespace Shortpad.Helpers.Common;

internal static class ActivityLog
{
    private sealed class VisibilityState { internal bool Visible; }
    private static readonly ConditionalWeakTable<Window, VisibilityState> Windows = new();
    private static bool registered;

    // Track application windows without recording window titles or external window contents.
    internal static void RegisterWindows()
    {
        if (registered) return;
        registered = true;
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, eventArgs) =>
        {
            if (sender is not Window window || window is MainWindow or ToastWindow) return;
            string? ns = window.GetType().Namespace;
            if (ns is not ("Shortpad.Windows.MainWindows" or "Shortpad.Windows.ToolWindows" or "Shortpad.Windows.AddWindows")) return;
            if (Windows.TryGetValue(window, out _)) return;
            var state = Windows.GetValue(window, _ => new VisibilityState { Visible = window.IsVisible });
            if (state.Visible) WindowShown(window.GetType().Name);
            window.IsVisibleChanged += (_, args) =>
            {
                bool visible = args.NewValue is true;
                if (visible && !state.Visible) WindowShown(window.GetType().Name);
                state.Visible = visible;
            };
        }), handledEventsToo: true);
    }

    internal static void WindowShown(string name) => AppLog.Info($"打开窗口：{name}");

    internal static void ActionTriggered(ButtonData action)
    {
        // Titles are user supplied. Bound their length and keep each event on one line.
        string title = new string((action.Title ?? "").Take(80).Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        string uid = Guid.TryParseExact(action.ActionUid, "N", out _) ? action.ActionUid : "未知";
        AppLog.Info($"触发动作：{title}，类型 {action.ActionType}，ID {uid}");
    }

    internal static void ActionFailed(ActionType? type, string reason) =>
        AppLog.Warn($"动作处理失败：类型 {type}，{reason}");
}
