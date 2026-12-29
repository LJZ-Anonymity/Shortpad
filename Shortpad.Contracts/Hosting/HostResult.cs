using Shortpad.Contracts.Plugins;
using System.Text.Json.Serialization;

namespace Shortpad.Contracts.Hosting
{
    /// <summary>
    /// 命令响应 payload。始终由客户端按 RequestId 投递给等待者。
    /// </summary>
    public sealed record HostResult(
        bool Ok,
        string? Error = null,
        string? ErrorCode = null,
        ModuleMetadata? Metadata = null
    )
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public IReadOnlyList<PluginMenuItem>? MenuItems { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public PluginSettingsPage? Settings { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public PluginActionOutcome? ActionOutcome { get; init; }
    }
}