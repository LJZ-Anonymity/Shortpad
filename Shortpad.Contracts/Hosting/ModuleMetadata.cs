using Shortpad.Contracts.Plugins;

namespace Shortpad.Contracts.Hosting
{
    /// <summary>
    /// 扩展 manifest 的传输快照。
    /// Version 以字符串传输（如 "1.2.3.4"），避免 System.Version 无法被 System.Text.Json 反序列化。
    /// 需要比较或排序时，由接收端使用 Version.TryParse 解析。
    /// </summary>
    public sealed record ModuleMetadata(
        string Id,
        string Name,
        string Version,
        string Author,
        string Description,
        bool HasContextMenu,
        byte[]? Icon,
        int MinHostApiVersion
    )
    {
        public IReadOnlyList<PluginActionDefinition>? Actions { get; init; }
        public bool HasSettings { get; init; }
    }
}