namespace Shortpad.Contracts.Plugins;

/// <summary>
/// Optional host-context initialization for menus and named actions.
/// Initialization must not trigger the plugin's default action.
/// </summary>
public interface IPluginInitialization
{
    Task InitializeAsync(IPluginHostContext context);
}
