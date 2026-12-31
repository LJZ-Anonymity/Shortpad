using System.Windows.Media;

namespace Shortpad.UI.Media;

public sealed record BuiltInIcon(string Name, string Path, string Keyword, ImageSource Image);

public static class BuiltInIconCatalog
{
    public const string Prefix = "shortpad-icon:";

    public static IReadOnlyList<BuiltInIcon> Items { get; } =
    [
        new("文件", "/Resources/Images/Actions/action_open_file.png", "File", LucideIcons.File),
        new("文件夹", "/Resources/Images/Actions/action_open_folder.png", "FolderOpen", LucideIcons.FolderOpen),
        new("运行", "/Resources/Images/Actions/action_run.png", "FilePlay", LucideIcons.FilePlay),
        new("外部链接", "shortpad-icon:ExternalLink", "ExternalLink", LucideIcons.ExternalLink),
        new("网址", "/Resources/Images/Actions/action_open_web.png", "Link", LucideIcons.Link),
        new("插件", "/Resources/Images/Actions/action_load_plugin.png", "Puzzle", LucideIcons.Puzzle),
        new("命令", "/Resources/Images/Actions/action_execute_command.png", "SquareTerminal", LucideIcons.SquareTerminal),
        new("文本片段", "/Resources/Images/Actions/action_text_snippet.png", "ClipboardList", LucideIcons.ClipboardList),
        new("组合动作", "/Resources/Images/Actions/action_sequence.png", "Workflow", LucideIcons.Workflow),
        new("动作页", "/Resources/Images/Actions/action_open_page.png", "LayoutGrid", LucideIcons.LayoutGrid),
        new("复制", "/Resources/Images/Actions/action_copy.png", "Files", LucideIcons.Files),
        new("剪切", "/Resources/Images/Actions/action_cut.png", "Scissors", LucideIcons.Scissors),
        new("编辑", "/Resources/Images/Actions/action_edit.png", "Pencil", LucideIcons.Pencil),
        new("导入", "/Resources/Images/Actions/action_import.png", "FileInput", LucideIcons.FileInput),
        new("粘贴", "/Resources/Images/Actions/paste_text.png", "ClipboardList", LucideIcons.ClipboardList),
        new("全局", "/Resources/Images/Scenes/scene_global.png", "Grid3x3", LucideIcons.Grid3x3),
        new("桌面", "/Resources/Images/Scenes/scene_desktop.png", "Monitor", LucideIcons.Monitor),
        new("设置", "/Resources/Images/Windows/window_settings.png", "Settings", LucideIcons.Settings),
        new("搜索", "/Resources/Images/Buttons/button_search.png", "Search", LucideIcons.Search),
        new("调色板", "shortpad-icon:Palette", "Palette", LucideIcons.Palette),
        new("文本记录", "shortpad-icon:ScrollText", "ScrollText", LucideIcons.ScrollText),
        new("文件输出", "shortpad-icon:FileOutput", "FileOutput", LucideIcons.FileOutput),
        new("指纹", "shortpad-icon:Fingerprint", "Fingerprint", LucideIcons.Fingerprint),
        new("文字", "shortpad-icon:Type", "Type", LucideIcons.Type),
        new("加号", "/Resources/Images/Buttons/button_add_scene.png", "Plus", LucideIcons.Plus),
        new("更多", "/Resources/Images/Buttons/button_more.png", "Ellipsis", LucideIcons.Ellipsis),
        new("关闭", "/Resources/Images/Buttons/button_close.png", "X", LucideIcons.X),
        new("电视", "shortpad-icon:Tv", "Tv", LucideIcons.Tv),
        new("地球", "/Resources/Images/Actions/action_open_url.png", "Globe", LucideIcons.Globe),
        new("粘贴", "/Resources/Images/Actions/action_paste.png", "ClipboardPaste", LucideIcons.ClipboardPaste),
        new("应用窗口", "/Resources/Images/Actions/action_start_app.png", "AppWindow", LucideIcons.AppWindow),
        new("圆形加号", "/Resources/Images/Buttons/button_add.png", "CirclePlus", LucideIcons.CirclePlus),
        new("垃圾桶", "/Resources/Images/Buttons/button_delete_scene.png", "Trash2", LucideIcons.Trash2),
        new("移动", "/Resources/Images/Buttons/button_drag.png", "Move", LucideIcons.Move),
        new("编辑方框", "/Resources/Images/Buttons/button_edit_scene.png", "SquarePen", LucideIcons.SquarePen),
        new("方框上箭头", "/Resources/Images/Buttons/button_float_action.png", "SquareChevronUp", LucideIcons.SquareChevronUp),
        new("圆形上箭头", "/Resources/Images/Buttons/button_float_actionpage.png", "CircleChevronUp", LucideIcons.CircleChevronUp),
        new("向上置顶", "/Resources/Images/Buttons/button_jump_to_pinned.png", "ArrowUpToLine", LucideIcons.ArrowUpToLine),
        new("图片", "/Resources/Images/Buttons/button_select_local_image.png", "Image", LucideIcons.Image),
        new("信息", "/Resources/Images/Menus/icon_info.png", "Info", LucideIcons.Info),
        new("打开方框", "/Resources/Images/Menus/menu_open_panel.png", "SquareArrowUp", LucideIcons.SquareArrowUp),
        new("退出方框", "/Resources/Images/Menus/menu_quit_app.png", "SquareArrowRightExit", LucideIcons.SquareArrowRightExit),
        new("重新加载", "/Resources/Images/Menus/menu_restart_app.png", "RotateCw", LucideIcons.RotateCw),
        new("日夜主题", "/Resources/Images/Menus/menu_toggle_theme.png", "SunMoon", LucideIcons.SunMoon),
        new("拖动手柄", "/Resources/Images/Scenes/scene_actions.png", "Grip", LucideIcons.Grip),
        new("锁定", "/Resources/Images/Scenes/scene_locked.png", "LockKeyhole", LucideIcons.LockKeyhole),
        new("底部面板", "/Resources/Images/Scenes/scene_taskbar.png", "PanelBottomDashed", LucideIcons.PanelBottomDashed),
        new("解锁", "/Resources/Images/Scenes/scene_unlocked.png", "LockKeyholeOpen", LucideIcons.LockKeyholeOpen),
        new("衣服", "/Resources/Images/Settings/settings_tab_appearance.png", "Shirt", LucideIcons.Shirt),
        new("水平滑块", "/Resources/Images/Settings/settings_tab_basic.png", "SlidersHorizontal", LucideIcons.SlidersHorizontal),
        new("禁止", "/Resources/Images/Settings/settings_tab_blacklist.png", "Ban", LucideIcons.Ban),
        new("手机", "/Resources/Images/Settings/settings_tab_main_window.png", "Smartphone", LucideIcons.Smartphone),
        new("暂停", "/Resources/Images/States/state_pause.png", "Pause", LucideIcons.Pause),
        new("播放", "/Resources/Images/States/state_play.png", "Play", LucideIcons.Play),
        new("十字定位", "/Resources/Images/Windows/pick_window.png", "Crosshair", LucideIcons.Crosshair),
        new("提示消息", "/Resources/Images/Windows/window_message.png", "MessageCircleExclamationPoint", LucideIcons.MessageCircleExclamationPoint),
        new("雷达", "shortpad-icon:Radar", "Radar", LucideIcons.Radar),
        new("键盘", "shortpad-icon:Keyboard", "Keyboard", LucideIcons.Keyboard),
        new("面板", "shortpad-icon:Panels", "Panels", LucideIcons.Panels),
        new("刷新图片", "shortpad-icon:ImageRefresh", "ImageRefresh", LucideIcons.ImageRefresh),
    ];

    public static bool TryResolve(string path, out ImageSource? image)
    {
        image = null;
        if (!path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var item = Items.FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase));
        image = item?.Image;
        return image != null;
    }
}
