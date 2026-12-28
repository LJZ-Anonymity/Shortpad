namespace Shortpad.Windows.MainWindows
{
    // Values match the historical LastPage values stored in the convention table.
    public enum SettingsPageId
    {
        Convention = 111,
        PanelTriggers = 121,
        Radial = 122,
        RadialActions = 123,
        FunctionShortcuts = 131,
        Blacklist = 141,
        Appearance = 151,
        About = 161,
        Privacy = 162,
        Logs = 171,
        Mcp = 211,
        Plugins = 311
    }

    public static class SettingsPageIds
    {
        public static SettingsPageId FromStored(int value) => value switch
        {
            111 => SettingsPageId.Convention,
            121 => SettingsPageId.PanelTriggers,
            122 => SettingsPageId.Radial,
            123 => SettingsPageId.RadialActions,
            131 => SettingsPageId.FunctionShortcuts,
            141 => SettingsPageId.Blacklist,
            151 => SettingsPageId.Appearance,
            161 => SettingsPageId.About,
            162 => SettingsPageId.Privacy,
            171 => SettingsPageId.Logs,
            211 => SettingsPageId.Mcp,
            311 => SettingsPageId.Plugins,
            _ => SettingsPageId.Convention
        };
    }
}
