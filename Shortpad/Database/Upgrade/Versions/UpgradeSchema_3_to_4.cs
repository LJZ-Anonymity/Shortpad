using Shortpad.Database.Core;
using System.Data.SQLite;

namespace Shortpad.Database.Upgrade.Versions;

/// <summary>数据库结构 3→4：为所有按钮表补充唯一动作 ID（ActionUid）。</summary>
internal sealed class UpgradeSchema_3_to_4 : IDatabaseUpgradeStep
{
    public int FromSchemaVersion => 3;
    public int ToSchemaVersion => 4;

    public void Upgrade(SQLiteConnection connection, DatabaseUpdateManager manager)
    {
        var db = manager._db2;
        Migrate(db.OpenConnection, db.GetAllTableNames());
    }

    internal static void Migrate(Func<SQLiteConnection> open, IEnumerable<string> tables)
    {
        using var db = open();
        // 表结构修改和旧数据回填必须在同一事务内完成，失败时整体回滚。
        using var tx = db.BeginTransaction();
        foreach (string table in tables)
        {
            string quoted = ButtonDatabase.QuoteIdentifier(table);
            bool exists = false;
            using (var columns = new SQLiteCommand($"PRAGMA table_info({quoted})", db, tx))
            using (var reader = columns.ExecuteReader())
                while (reader.Read()) if (string.Equals(reader.GetString(1), "ActionUid", StringComparison.OrdinalIgnoreCase)) exists = true;
            if (!exists)
            {
                using var alter = new SQLiteCommand($"ALTER TABLE {quoted} ADD COLUMN ActionUid TEXT", db, tx);
                alter.ExecuteNonQuery();
            }
            // 为存量动作生成 32 位十六进制随机 ID；已存在的非空值保持不变。
            using var fill = new SQLiteCommand(
                $"UPDATE {quoted} SET ActionUid = lower(hex(randomblob(16))) WHERE ActionUid IS NULL OR ActionUid = ''", db, tx);
            fill.ExecuteNonQuery();
        }
        tx.Commit();
    }
}
