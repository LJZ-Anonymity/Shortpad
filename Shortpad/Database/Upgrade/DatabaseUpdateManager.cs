using Shortpad.Database.Upgrade.Versions;
using Shortpad.Windows.ToolWindows;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using System.Data.SQLite;
using Shortpad.Managers;
using System.IO;

namespace Shortpad.Database.Upgrade
{
    /// <summary>
    /// 数据库升级管理器（基于 SchemaVersion 的结构版本控制）
    /// </summary>
    public class DatabaseUpdateManager : IDisposable
    {
        private static readonly string[] UpgradeDatabaseFiles = { "Setting.db", "Button.db", "ActionPage.db" };

        private readonly List<IDatabaseUpgradeStep> _upgradeSteps; // 升级步骤列表
        private readonly int _latestSchemaVersion; // 当前程序支持的最新结构版本
        public readonly ButtonDatabase _db2 = new(); // 按钮数据库对象
        private bool _disposed = false; // 标记是否已释放资源

        public DatabaseUpdateManager()
        {
            _upgradeSteps = new List<IDatabaseUpgradeStep>
            {
                // 初始化所有从低到高的结构升级步骤
                new UpgradeSchema_1_to_2()
            }; // 升级步骤列表

            // 计算当前最新结构版本号
            _latestSchemaVersion = _upgradeSteps.Count > 0
                ? _upgradeSteps.Max(s => s.ToSchemaVersion)
                : 1;
        }

        /// <summary>
        /// 检查并升级数据库。升级前生成一致性快照，失败时自动回滚。
        /// </summary>
        /// <returns>升级成功或无需升级时为 true；失败并已回滚时为 false。</returns>
        public bool CheckAndUpgradeDatabase()
        {
            int currentSchemaVersion = DetectCurrentSchemaVersion(); // 获取当前数据库结构版本号
            if (currentSchemaVersion >= _latestSchemaVersion)
            {
                EnsureSchemaVersionRecord(_latestSchemaVersion);
                return true;
            }

            DatabaseSnapshot? snapshot = null;
            LoadingWindow loadingWindow = new(); // 创建加载窗口
            loadingWindow.Show(); // 显示加载窗口
            try
            {
                snapshot = DatabaseSnapshot.Create(UpgradeDatabaseFiles);

                while (true)
                {
                    var step = _upgradeSteps.FirstOrDefault(s => s.FromSchemaVersion == currentSchemaVersion);
                    if (step == null) break;

                    using (var conn = SettingDatabase.OpenConnection())
                    using (var transaction = conn.BeginTransaction())
                    {
                        step.Upgrade(conn, this);
                        SetCurrentSchemaVersion(conn, step.ToSchemaVersion);
                        transaction.Commit();
                    }

                    currentSchemaVersion = step.ToSchemaVersion;
                }

                snapshot.Delete(); // 升级成功，清理临时快照
                return true;
            }
            catch (Exception ex)
            {
                var toast = new ToastManager();

                if (snapshot is null)
                {
                    // 备份阶段就失败了，数据库尚未被修改
                    toast.Show($"数据库升级未开始：无法创建备份，已保留原库不动。{ex.Message}", ToastType.Error);
                    return false;
                }

                bool restored = snapshot.Restore();
                toast.Show(
                    restored
                        ? $"数据库升级失败，已自动恢复到升级前状态。备份保留在：{snapshot.Folder}"
                        : $"数据库升级失败，自动恢复未完成，请用下列目录中的文件手动恢复：{snapshot.Folder}",
                    ToastType.Error);
                return false;
            }
            finally
            {
                loadingWindow.Close(); // 关闭加载窗口
            }
        }

        // 释放资源
        public void Dispose()
        {
            Dispose(true); // 释放托管资源
            GC.SuppressFinalize(this); // 调用终结器（析构器）以释放非托管资源
        }

        /// <summary>
        /// 释放资源的受保护实现
        /// </summary>
        /// <param name="disposing"> 是否释放托管资源 </param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed) _disposed = true; // 防止重复释放
        }

        #region SchemaVersion 帮助方法

        /// <summary>
        /// 读取当前结构版本。没有版本记录时按是否为首次安装分别处理：
        /// 新库直接视为最新版本，历史库回退到 1 让升级步骤执行。
        /// </summary>
        private int DetectCurrentSchemaVersion()
        {
            // 首次安装：库是本次启动才创建的，直接标记为最新，不执行历史迁移。
            if (SettingDatabase.WasCreatedThisRun) return _latestSchemaVersion;

            if (!TableExists("SchemaVersion")) return 1;

            return ReadSchemaVersion() ?? 1;
        }

        /// <summary>
        /// 确保 SchemaVersion 表存在且有一条记录
        /// </summary>
        private void EnsureSchemaVersionRecord(int version)
        {
            using var connection = SettingDatabase.OpenConnection();
            EnsureSchemaVersionTable(connection);
            if (ReadSchemaVersion(connection) is null)
            {
                SetCurrentSchemaVersion(connection, version);
            }
        }

        private void EnsureSchemaVersionTable(SQLiteConnection connection)
        {
            string createTableSql = @"
            CREATE TABLE IF NOT EXISTS SchemaVersion
            (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                Version INTEGER NOT NULL
            );";
            using var createCmd = new SQLiteCommand(createTableSql, connection);
            createCmd.ExecuteNonQuery();
        }

        private bool TableExists(string tableName)
        {
            using var connection = SettingDatabase.OpenConnection();
            string sql = "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = @name;";
            using var cmd = new SQLiteCommand(sql, connection);
            cmd.Parameters.AddWithValue("@name", tableName);
            return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
        }

        private int? ReadSchemaVersion()
        {
            using var connection = SettingDatabase.OpenConnection();
            return ReadSchemaVersion(connection);
        }

        private static int? ReadSchemaVersion(SQLiteConnection connection)
        {
            try
            {
                string selectSql = "SELECT Version FROM SchemaVersion WHERE Id = 1;";
                using var cmd = new SQLiteCommand(selectSql, connection);
                var result = cmd.ExecuteScalar();
                if (result is null || result == DBNull.Value) return null;
                return Convert.ToInt32(result);
            }
            catch (SQLiteException)
            {
                return null; // SchemaVersion 表尚不存在
            }
        }

        private static void SetCurrentSchemaVersion(SQLiteConnection connection, int version)
        {
            string upsertSql = "INSERT OR REPLACE INTO SchemaVersion (Id, Version) VALUES (1, @Version);";
            using var cmd = new SQLiteCommand(upsertSql, connection);
            cmd.Parameters.AddWithValue("@Version", version);
            cmd.ExecuteNonQuery();
        }

        #endregion
    }
}
