using Shortpad.Database.Core;
using Shortpad.Helpers.Platform;
using System.Data.SQLite;
using System.IO;

namespace Shortpad.Database.Upgrade
{
    /// <summary>
    /// 跨数据库的结构版本记录。升级步骤可能同时改动多个库，
    /// 因此每个受管库都保存一份 SchemaVersion，便于发现“只升级了一半”的状态。
    /// </summary>
    internal static class SchemaVersionLedger
    {
        /// <summary>升级步骤可能触及的数据库，顺序即检查顺序。</summary>
        public static readonly IReadOnlyList<string> TrackedFiles =
            new[] { "Setting.db", "Button.db", "ActionPage.db" };

        /// <summary>每个库的版本；缺记录按版本 1 计，缺文件则跳过。</summary>
        public static IReadOnlyList<int> ReadVersions() => ReadVersions(AppPathHelper.DatabaseFolder);

        /// <summary>指定数据库目录读取版本，便于测试隔离到临时目录。</summary>
        internal static IReadOnlyList<int> ReadVersions(string databaseFolder)
            => ReadVersionMap(databaseFolder).Values.ToList();

        /// <summary>
        /// 读取每个库的版本记录，保留文件名到版本的映射；后续补齐版本时可直接跳过已一致的库。
        /// </summary>
        internal static Dictionary<string, int> ReadVersionMap(string databaseFolder)
        {
            var found = new Dictionary<string, int>(TrackedFiles.Count, StringComparer.Ordinal);
            foreach (string fileName in TrackedFiles)
            {
                using var connection = TryOpen(databaseFolder, fileName);
                if (connection is null) continue;
                found[fileName] = SchemaVersionStore.Read(connection) ?? 1;
            }

            return found;
        }

        internal static Dictionary<string, int> ReadVersionMap()
            => ReadVersionMap(AppPathHelper.DatabaseFolder);

        /// <summary>把指定版本写入所有受管库，失败时静默跳过以便调用方继续。</summary>
        public static void AlignRecords(int version, string? skipFile = null,
            IReadOnlyDictionary<string, int>? knownVersions = null)
            => AlignRecords(AppPathHelper.DatabaseFolder, version, skipFile, knownVersions);

        internal static void AlignRecords(string databaseFolder, int version, string? skipFile = null,
            IReadOnlyDictionary<string, int>? knownVersions = null)
        {
            foreach (string fileName in TrackedFiles)
            {
                if (fileName == skipFile) continue;

                // 已经读到版本且与目标一致时无需再次开库检查
                if (knownVersions != null
                    && knownVersions.TryGetValue(fileName, out int knownVersion)
                    && knownVersion == version)
                    continue;

                using var connection = TryOpen(databaseFolder, fileName);
                if (connection is null) continue;

                try
                {
                    if (SchemaVersionStore.Read(connection) is int current && current >= version) continue;
                    SchemaVersionStore.Write(connection, version);
                }
                catch (SQLiteException)
                {
                    // 记录同步失败不影响已提交的迁移，下次启动会重试补齐
                }
            }
        }

        public static SQLiteConnection? TryOpen(string fileName)
            => TryOpen(AppPathHelper.DatabaseFolder, fileName);

        internal static SQLiteConnection? TryOpen(string databaseFolder, string fileName)
        {
            string path = Path.Combine(databaseFolder, fileName);
            if (!File.Exists(path)) return null;

            try
            {
                return DatabaseHelper.OpenConnection(databaseFolder, fileName);
            }
            catch (SQLiteException)
            {
                return null;
            }
        }
    }
}
