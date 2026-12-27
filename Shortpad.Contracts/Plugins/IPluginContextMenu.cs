namespace Shortpad.Contracts.Plugins;

/// <summary>Optional menu support. Calls run in the plugin host on its UI dispatcher.</summary>
public interface IPluginContextMenu
{
    IReadOnlyList<PluginMenuItem> GetMenuItems();
    Task InvokeMenuItemAsync(string itemId);
}

/// <summary>Flat menu item. IDs must be unique within the plugin.</summary>
public sealed record PluginMenuItem(string Id, string Label, bool Enabled = true);
