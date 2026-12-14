using Shortpad.Database.Core;
using System.Data.SQLite;

namespace Shortpad.Database.Upgrade.Versions
{
    /// <summary>
    /// 数据库结构从版本 2 升级到版本 3：为 Convention 表补充 PanelTitle 列。
    /// 老库不会重跑建表语句，因此必须用 ALTER TABLE 显式补列。
    /// </summary>
    internal class UpgradeSchema_2_to_3 : IDatabaseUpgradeStep
    {
        public int FromSchemaVersion => 2; // 升级前的结构版本号
        public int ToSchemaVersion => 3;   // 升级后的结构版本号

        public void Upgrade(SQLiteConnection connection, DatabaseUpdateManager manager)
        {
            if (ColumnExists(connection, "Convention", "PanelTitle")) return; // 已存在则跳过，保证可重入

            using var command = new SQLiteCommand(
                "ALTER TABLE Convention ADD COLUMN PanelTitle TEXT;", connection);
            command.ExecuteNonQuery();

            // 已有数据行补上默认标题，避免标题栏显示空白
            using var fill = new SQLiteCommand(
                "UPDATE Convention SET PanelTitle = @PanelTitle WHERE PanelTitle IS NULL OR PanelTitle = '';",
                connection);
            fill.Parameters.AddWithValue("@PanelTitle",
                Shortpad.Database.SettingRepositories.ConventionRepository.DefaultPanelTitle);
            fill.ExecuteNonQuery();
        }

        /// <summary>
        /// 判断表中是否已有指定列。SQLite 没有 IF NOT EXISTS 形式的 ADD COLUMN，
        /// 需要先查 PRAGMA 以支持重复执行。
        /// </summary>
        private static bool ColumnExists(SQLiteConnection connection, string table, string column)
        {
            using var command = new SQLiteCommand($"PRAGMA table_info({table});", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                // 列名位于第 2 列
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }
    }
}