using System.Windows.Media;

namespace Shortpad.UI.Media;

/// <summary>
/// 旧版 PNG 图标资源路径到 WPF 矢量图标的兼容映射。
/// 用于历史数据库或旧配置中保存的 pack URI / 资源路径。
/// </summary>
public static class LegacyIconMap
{
    private static readonly IReadOnlyDictionary<string, ImageSource> Icons =
        new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase)
        {
            ["/Resources/Images/Actions/action_copy.png"] = LucideIcons.Files,
            ["/Resources/Images/Actions/action_cut.png"] = LucideIcons.Scissors,
            ["/Resources/Images/Actions/action_edit.png"] = LucideIcons.Pencil,
            ["/Resources/Images/Actions/action_import.png"] = LucideIcons.FileInput,
            ["/Resources/Images/Actions/action_open_file.png"] = LucideIcons.File,
            ["/Resources/Images/Actions/action_open_folder.png"] = LucideIcons.FolderOpen,
            ["/Resources/Images/Actions/action_open_url.png"] = LucideIcons.Globe,
            ["/Resources/Images/Actions/action_open_web.png"] = LucideIcons.Link,
            ["/Resources/Images/Actions/action_paste.png"] = LucideIcons.ClipboardPaste,
            ["/Resources/Images/Actions/action_run.png"] = LucideIcons.FilePlay,
            ["/Resources/Images/Actions/action_load_plugin.png"] = LucideIcons.Puzzle,
            ["/Resources/Images/Actions/action_execute_command.png"] = LucideIcons.SquareTerminal,
            ["/Resources/Images/Actions/action_start_app.png"] = LucideIcons.AppWindow,
            ["/Resources/Images/Actions/paste_text.png"] = LucideIcons.ClipboardList,
            ["/Resources/Images/Actions/action_text_snippet.png"] = LucideIcons.ClipboardList,
            ["/Resources/Images/Actions/action_sequence.png"] = LucideIcons.Workflow,
            ["/Resources/Images/Actions/action_open_page.png"] = LucideIcons.LayoutGrid,
            ["/Resources/Images/Buttons/button_add.png"] = LucideIcons.CirclePlus,
            ["/Resources/Images/Buttons/button_add_scene.png"] = LucideIcons.Plus,
            ["/Resources/Images/Buttons/button_close.png"] = LucideIcons.X,
            ["/Resources/Images/Buttons/button_delete_scene.png"] = LucideIcons.Trash2,
            ["/Resources/Images/Buttons/button_drag.png"] = LucideIcons.Move,
            ["/Resources/Images/Buttons/button_edit_scene.png"] = LucideIcons.SquarePen,
            ["/Resources/Images/Buttons/button_float_action.png"] = LucideIcons.SquareChevronUp,
            ["/Resources/Images/Buttons/button_float_actionpage.png"] = LucideIcons.CircleChevronUp,
            ["/Resources/Images/Buttons/button_jump_to_pinned.png"] = LucideIcons.ArrowUpToLine,
            ["/Resources/Images/Buttons/button_more.png"] = LucideIcons.Ellipsis,
            ["/Resources/Images/Buttons/button_pin_to_desktop.png"] = PanelPinIcons.Pin,
            ["/Resources/Images/Buttons/button_search.png"] = LucideIcons.Search,
            ["/Resources/Images/Buttons/button_select_local_image.png"] = LucideIcons.Image,
            ["/Resources/Images/Buttons/button_unpin_from_desktop.png"] = PanelPinIcons.Unpin,
            ["/Resources/Images/Menus/icon_info.png"] = LucideIcons.Info,
            ["/Resources/Images/Menus/menu_open_panel.png"] = LucideIcons.SquareArrowUp,
            ["/Resources/Images/Menus/menu_quit_app.png"] = LucideIcons.SquareArrowRightExit,
            ["/Resources/Images/Menus/menu_restart_app.png"] = LucideIcons.RotateCw,
            ["/Resources/Images/Menus/menu_toggle_theme.png"] = LucideIcons.SunMoon,
            ["/Resources/Images/Scenes/scene_actions.png"] = LucideIcons.Grip,
            ["/Resources/Images/Scenes/scene_common.png"] = LucideIcons.LayoutGrid,
            ["/Resources/Images/Scenes/scene_desktop.png"] = LucideIcons.Monitor,
            ["/Resources/Images/Scenes/scene_global.png"] = LucideIcons.Grid3x3,
            ["/Resources/Images/Scenes/scene_locked.png"] = LucideIcons.LockKeyhole,
            ["/Resources/Images/Scenes/scene_taskbar.png"] = LucideIcons.PanelBottomDashed,
            ["/Resources/Images/Scenes/scene_unlocked.png"] = LucideIcons.LockKeyholeOpen,
            ["/Resources/Images/Settings/settings_tab_appearance.png"] = LucideIcons.Shirt,
            ["/Resources/Images/Settings/settings_tab_basic.png"] = LucideIcons.SlidersHorizontal,
            ["/Resources/Images/Settings/settings_tab_blacklist.png"] = LucideIcons.Ban,
            ["/Resources/Images/Settings/settings_tab_main_window.png"] = LucideIcons.Smartphone,
            ["/Resources/Images/States/state_pause.png"] = LucideIcons.Pause,
            ["/Resources/Images/States/state_play.png"] = LucideIcons.Play,
            ["/Resources/Images/Windows/pick_window.png"] = LucideIcons.Crosshair,
            ["/Resources/Images/Windows/window_message.png"] = LucideIcons.MessageCircleExclamationPoint,
            ["/Resources/Images/Windows/window_settings.png"] = LucideIcons.Settings,
        };

    /// <summary>保存后仍保持默认动作图标可识别，且不将其光栅化着色。</summary>
    public static bool TryGetActionDefaultPath(ImageSource? source, out string path)
    {
        path = source switch
        {
            _ when ReferenceEquals(source, LucideIcons.FilePlay) => "/Resources/Images/Actions/action_run.png",
            _ when ReferenceEquals(source, LucideIcons.Link) => "/Resources/Images/Actions/action_open_web.png",
            _ when ReferenceEquals(source, LucideIcons.Puzzle) => "/Resources/Images/Actions/action_load_plugin.png",
            _ when ReferenceEquals(source, LucideIcons.SquareTerminal) => "/Resources/Images/Actions/action_execute_command.png",
            _ when ReferenceEquals(source, LucideIcons.ClipboardList) => "/Resources/Images/Actions/action_text_snippet.png",
            _ when ReferenceEquals(source, LucideIcons.Files) => "/Resources/Images/Actions/action_copy.png",
            _ when ReferenceEquals(source, LucideIcons.Workflow) => "/Resources/Images/Actions/action_sequence.png",
            _ when ReferenceEquals(source, LucideIcons.LayoutGrid) => "/Resources/Images/Actions/action_open_page.png",
            _ => ""
        };
        return path.Length != 0;
    }

    /// <summary>所有被兼容映射覆盖的旧资源路径。</summary>
    public static IReadOnlyCollection<string> LegacyPaths => (IReadOnlyCollection<string>)Icons.Keys;

    public static bool TryResolve(string? legacyPath, out ImageSource? icon)
    {
        if (string.IsNullOrWhiteSpace(legacyPath))
        {
            icon = null;
            return false;
        }

        if (BuiltInIconCatalog.TryResolve(legacyPath.Trim(), out icon)) return true;

        string normalized = legacyPath.Trim().Replace('\\', '/');
        const string packPrefix = "pack://application:,,,";
        if (normalized.StartsWith(packPrefix, StringComparison.OrdinalIgnoreCase))
            normalized = normalized.Substring(packPrefix.Length);

        int componentIndex = normalized.IndexOf(";component", StringComparison.OrdinalIgnoreCase);
        if (componentIndex >= 0)
            normalized = normalized.Substring(componentIndex + ";component".Length);

        if (!normalized.StartsWith("/", StringComparison.Ordinal))
            normalized = "/" + normalized;

        return Icons.TryGetValue(normalized, out icon);
    }
}
