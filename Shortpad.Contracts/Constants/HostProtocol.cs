using System.IO;

namespace Shortpad.Contracts.Constants
{
    public static partial class HostProtocol
    {
        // 协议版本：插件契约及宿主命名迁移 → 5
        public const int Version = 5;

        public const string PipePrefix = "Shortpad-plugin-";
        public const string HostExecutableName = "Shortpad.PluginHost.exe";

        // 统一错误码（宿主端与客户端共用）
        public const string ErrorVersionMismatch = "ERR_VERSION_MISMATCH";
        public const string ErrorInvalidEnvelope = "ERR_INVALID_ENVELOPE";
        public const string ErrorUnknownCommand = "ERR_UNKNOWN_COMMAND";
        public const string ErrorCommandTimeout = "ERR_COMMAND_TIMEOUT";
        public const string ErrorConnectionLost = "ERR_CONNECTION_LOST";
        public const string ErrorHandshakeFailed = "ERR_HANDSHAKE_FAILED";
        public const string ErrorDeserialize = "ERR_DESERIALIZE";

        // 契约升级新增
        public const string ErrorInvalidPluginId = "ERR_INVALID_PLUGIN_ID";
        public const string ErrorHostApiTooOld = "ERR_HOST_API_TOO_OLD";
        public const string ErrorMenuUnsupported = "ERR_MENU_UNSUPPORTED";
        public const string ErrorInvalidMenu = "ERR_INVALID_MENU";

        // ── 数据目录约定 ───────────────────────────────────────────────
        // Local  : %LocalAppData%\Shortpad\ExtensionData\<Id>\   （数据库/缓存）
        // Roaming: %AppData%\Shortpad\ExtensionData\<Id>\        （配置 JSON）
        // 客户端与宿主都通过下面的辅助方法计算，保证路径一致。

        [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Za-z0-9]+(?:[.-][A-Za-z0-9]+)*$")]
        private static partial System.Text.RegularExpressions.Regex ValidPluginIdRegex();

        public static bool IsValidPluginId(string? id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            if (id == "." || id == "..") return false;
            return ValidPluginIdRegex().IsMatch(id);
        }

        public static string GetPluginDataDirectory(string pluginDataRoot, string pluginId)
        {
            if (string.IsNullOrWhiteSpace(pluginDataRoot))
                throw new ArgumentException("扩展数据根目录不能为空", nameof(pluginDataRoot));

            string validId = ValidatePluginId(pluginId);
            string rootFull = Path.GetFullPath(pluginDataRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string targetFull = Path.GetFullPath(Path.Combine(rootFull, validId));

            if (!targetFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || string.Equals(targetFull, rootFull, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"扩展数据目录越界: {targetFull}");
            }

            return targetFull;
        }

        public static string DeletePluginDataDirectory(string pluginDataRoot, string pluginId)
        {
            string targetFull = GetPluginDataDirectory(pluginDataRoot, pluginId);
            if (Directory.Exists(targetFull))
            {
                Directory.Delete(targetFull, recursive: true);
            }
            return targetFull;
        }

        private static string ValidatePluginId(string id)
        {
            if (!IsValidPluginId(id))
            {
                throw new ArgumentException($"非法扩展 Id: '{id}'", nameof(id));
            }
            return id;
        }
    }
}
