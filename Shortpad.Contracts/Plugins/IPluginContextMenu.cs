namespace Shortpad.Contracts.Plugins;

/// <summary>可选的菜单支持。回调在插件宿主中由 UI 调度器线程执行。</summary>
public interface IPluginContextMenu
{
    IReadOnlyList<PluginMenuItem> GetMenuItems();
    Task InvokeMenuItemAsync(string itemId);
}

/// <summary>扁平菜单项。同一插件内 ID 必须唯一。</summary>
public sealed record PluginMenuItem(string Id, string Label, bool Enabled = true);
