using Shortpad.Helpers.Platform;
using System.Data.SQLite;
using System.IO;

namespace Shortpad.Database.Core
{
    /// <summary>
    /// 数据库工具类，提供通用的数据库操作方法
    /// </summary>
    public static class DatabaseHelper
    {
        /// <summary>
        /// 获取数据库连接字符串
        /// </summary>
        /// <param name="databaseFileName">数据库文件名</param>
        public static string GetConnectionString(string databaseFileName)
            => GetConnectionString(AppPathHelper.DatabaseFolder, databaseFileName);

        /// <summary>
        /// 获取指定目录下数据库的连接字符串
        /// </summary>
        public static string GetConnectionString(string databaseFolder, string databaseFileName)
        {
            string dbPath = Path.Combine(databaseFolder, databaseFileName);
            return new SQLiteConnectionStringBuilder("Pooling=true;Max Pool Size=100;Journal Mode=Wal;")
                { DataSource = dbPath }.ConnectionString;
        }

        /// <summary>
        /// 确保数据库目录存在
        /// </summary>
        public static void EnsureDatabaseDirectoryExists() => AppPathHelper.EnsureDirectoryExists(AppPathHelper.DatabaseFolder);

        /// <summary>
        /// 打开数据库连接
        /// </summary>
        /// <param name="databaseFileName">数据库文件名</param>
        public static SQLiteConnection OpenConnection(string databaseFileName)
            => OpenConnection(AppPathHelper.DatabaseFolder, databaseFileName);

        /// <summary>
        /// 在指定目录打开数据库连接（供测试隔离到临时目录）
        /// </summary>
        public static SQLiteConnection OpenConnection(string databaseFolder, string databaseFileName)
        {
            var connection = new SQLiteConnection(GetConnectionString(databaseFolder, databaseFileName));
            connection.BusyTimeout = 30000; // 设置超时时间为 30 秒
            try { connection.Open(); return connection; }
            catch { connection.Dispose(); throw; }
        }
    }
} 
