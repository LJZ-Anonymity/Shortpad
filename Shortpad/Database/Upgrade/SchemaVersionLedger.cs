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
        {
            var found = new List<int>(TrackedFiles.Count);
            foreach (string fileName in TrackedFiles)
            {
                using var connection = TryOpen(databaseFolder, fileName);
                if (connection is null) continue;
                found.Add(SchemaVersionStore.Read(connection) ?? 1);
            }

            return found;
        }

        /// <summary>把指定版本写入所有受管库，失败时静默跳过以便调用方继续。</summary>
        public static void AlignRecords(int version, string? skipFile = null)
            => AlignRecords(AppPathHelper.DatabaseFolder, version, skipFile);

        internal static void AlignRecords(string databaseFolder, int version, string? skipFile = null)
        {
            foreach (string fileName in TrackedFiles)
            {
                if (fileName == skipFile) continue;

                using var connection = TryOpen(databaseFolder, fileName);
                if (connection is null) continue;

                try
                {
                    if (SchemaVersionStore.Read(connection) == version) continue;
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
