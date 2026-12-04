using Shortpad.Contracts.Models;

namespace Shortpad.Models.Settings
{
    public sealed class McpSettingsRecord
    {
        public int Id { get; set; } = 1;
        public bool IsEnabled { get; set; }
        public int Port { get; set; } = 37125;
        public bool AllowLanAccess { get; set; }
        public string AccessToken { get; set; } = string.Empty;
        public int RateLimitPerMinute { get; set; } = 60;

        public HashSet<ActionType> AllowedActionTypes { get; set; } =
        [
            ActionType.OpenFile,
            ActionType.OpenWebsite,
            ActionType.OpenUwpApp
        ];
    }
}