using System.IO;

namespace Shortpad.Contracts.Constants
{
    public static partial class HostProtocol
    {
        // 协议版本：插件契约及宿主命名迁移 → 5
        public const int Version = 9;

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
        public const string ErrorBusy = "ERR_BUSY";
        public const string ErrorCancelUnavailable = "ERR_CANCEL_UNAVAILABLE";

        // 契约升级新增
        public const string ErrorInvalidPluginId = "ERR_INVALID_PLUGIN_ID";
        public const string ErrorHostApiTooOld = "ERR_HOST_API_TOO_OLD";
        public const string ErrorMenuUnsupported = "ERR_MENU_UNSUPPORTED";
        public const string ErrorInvalidMenu = "ERR_INVALID_MENU";

        // ── 数据目录约定 ───────────────────────────────────────────────
        // 客户端传入 PluginData 根目录，宿主通过以下方法定位每个插件的数据。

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
                throw new ArgumentException("插件数据根目录不能为空", nameof(pluginDataRoot));

            if (!Path.IsPathFullyQualified(pluginDataRoot))
                throw new ArgumentException("插件数据根目录必须为绝对路径", nameof(pluginDataRoot));

            string validId = ValidatePluginId(pluginId);
            string rootFull = Path.GetFullPath(pluginDataRoot);
            string targetFull = Path.GetFullPath(Path.Combine(rootFull, validId));
            string relative = Path.GetRelativePath(rootFull, targetFull);

            if (relative == "." || Path.IsPathRooted(relative) || relative == ".." ||
                relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"插件数据目录越界: {targetFull}");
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
