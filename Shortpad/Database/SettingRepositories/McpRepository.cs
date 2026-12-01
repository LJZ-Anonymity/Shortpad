using Shortpad.Database.Core;
using System.Data.SQLite;

namespace Shortpad.Database.SettingRepositories
{
    public class McpRepository
    {
        /// <summary>
        /// 打开数据库连接
        /// </summary>
        public static SQLiteConnection OpenConnection() => DatabaseHelper.OpenConnection("Setting.db");
    }
}