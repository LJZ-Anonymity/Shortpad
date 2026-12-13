using System.Data.SQLite;

namespace Shortpad.Database.Upgrade
{
    /// <summary>
    /// 结构版本记录（SchemaVersion）。每个数据库文件各存一份，
    /// 以 Setting.db 的记录为准，其余库作为副本便于检测不一致。
    /// </summary>
    internal static class SchemaVersionStore
    {
        public const string TableName = "SchemaVersion";

        /// <summary>读取版本号；表不存在或没有记录时返回 null。</summary>
        public static int? Read(SQLiteConnection connection)
        {
            try
            {
                using var cmd = new SQLiteCommand(
                    "SELECT Version FROM SchemaVersion WHERE Id = 1;", connection);
                var result = cmd.ExecuteScalar();
                if (result is null || result == DBNull.Value) return null;
                return Convert.ToInt32(result);
            }
            catch (SQLiteException)
            {
                return null; // 表尚不存在
            }
        }

        /// <summary>写入版本号，必要时先建表。</summary>
        public static void Write(SQLiteConnection connection, int version)
        {
            EnsureTable(connection);
            using var cmd = new SQLiteCommand(
                "INSERT OR REPLACE INTO SchemaVersion (Id, Version) VALUES (1, @Version);", connection);
            cmd.Parameters.AddWithValue("@Version", version);
            cmd.ExecuteNonQuery();
        }

        private static void EnsureTable(SQLiteConnection connection)
        {
            const string sql = @"
            CREATE TABLE IF NOT EXISTS SchemaVersion
            (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                Version INTEGER NOT NULL
            );";
            using var cmd = new SQLiteCommand(sql, connection);
            cmd.ExecuteNonQuery();
        }
    }
}
