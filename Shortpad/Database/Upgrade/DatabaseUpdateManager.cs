using Shortpad.Data.Sqlite;
using Shortpad.Database.Upgrade.Versions;
using Shortpad.Windows.ToolWindows;
using Shortpad.Contracts.Models;
using Shortpad.Helpers.Common;
using Shortpad.Database.Core;
using System.Data.SQLite;
using Shortpad.Managers;
using System.IO;

namespace Shortpad.Database.Upgrade
{
    /// <summary>
    /// 数据库升级管理器（基于 SchemaVersion 的结构版本控制）
    /// </summary>
    public class DatabaseUpdateManager
    {
        /// <summary>升级步骤可能同时改动这些库，因此都要纳入版本记录与备份。</summary>
        private static readonly string[] TrackedDatabaseFiles = SchemaVersionLedger.TrackedFiles.ToArray();

        private readonly List<IDatabaseUpgradeStep> _upgradeSteps; // 升级步骤列表
        private readonly int _latestSchemaVersion; // 当前程序支持的最新结构版本
        public readonly ButtonDatabase _db2 = new(); // 按钮数据库对象

        public DatabaseUpdateManager()
        {
            _upgradeSteps = new List<IDatabaseUpgradeStep>
            {
                // 初始化所有从低到高的结构升级步骤
                new UpgradeSchema_1_to_2(),
                new UpgradeSchema_2_to_3(),
                new UpgradeSchema_3_to_4()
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
            int lowest, highest;
            try { (lowest, highest) = DetectSchemaVersions(); }
            catch (Exception ex)
            {
                AppLog.Error("无法读取数据库版本", ex);
                return false;
            }

            if (highest > _latestSchemaVersion)
            {
                AppLog.Error("数据库版本高于当前程序支持的版本");
                return false;
            }

            if (lowest >= _latestSchemaVersion)
            {
                try { AlignSchemaVersionRecords(_latestSchemaVersion); return true; }
                catch (Exception ex) { AppLog.Error("无法同步数据库版本", ex); return false; }
            }

            int currentSchemaVersion = lowest;
            DatabaseSnapshot? snapshot = null;

            // 加载窗口依赖主题与数据库初始化，库本身损坏时创建它会抛异常并掩盖真实原因。
            // 因此延后到确认可以安全显示时再创建，失败路径不依赖任何 UI。
            LoadingWindow? loadingWindow = null;
            try
            {
                snapshot = DatabaseSnapshot.Create(TrackedDatabaseFiles);

                loadingWindow = new LoadingWindow();
                loadingWindow.Show();

                while (true)
                {
                    var step = _upgradeSteps.FirstOrDefault(s => s.FromSchemaVersion == currentSchemaVersion);
                    if (step == null) break;

                    using (var conn = SettingDatabase.OpenConnection())
                    using (var transaction = conn.BeginTransaction())
                    {
                        step.Upgrade(conn, this);
                        if ((SchemaVersionStore.Read(conn, transaction) ?? 1) < step.ToSchemaVersion)
                            SchemaVersionStore.Write(conn, step.ToSchemaVersion, transaction);
                        transaction.Commit();
                    }

                    // 事务提交后再同步其余库，避免出现“别的库已更新、Setting.db 却回滚”的状态
                    SchemaVersionLedger.AlignRecords(step.ToSchemaVersion, skipFile: "Setting.db");

                    currentSchemaVersion = step.ToSchemaVersion;
                }

                snapshot.Delete(); // 升级成功，清理临时快照
                return true;
            }
            catch (Exception ex)
            {
                // 失败路径必须能在 UI 尚未就绪时安全执行：ToastManager 依赖主题资源，
                // 这里改为写日志，由调用方决定如何告知用户。
                AppLog.Error("数据库升级失败", ex);

                if (snapshot is null)
                {
                    // 备份阶段就失败了，数据库尚未被修改
                    return false;
                }

                bool restored = snapshot.Restore();
                if (restored)
                    AppLog.Warn($"已回滚到升级前状态，备份保留在：{snapshot.Folder}");
                else
                    AppLog.Error($"自动恢复未完成，请用下列目录中的文件手动恢复：{snapshot.Folder}");

                return false;
            }
            finally
            {
                loadingWindow?.Close(); // 关闭加载窗口（可能尚未创建）
            }
        }

        #region SchemaVersion 帮助方法

        /// <summary>
        /// 读取所有受管数据库的版本，返回最低与最高值。某个库缺记录时按版本 1 计，
        /// 避免“只改了部分库”的状态被当成最新版本而跳过迁移。
        /// </summary>
        private (int Lowest, int Highest) DetectSchemaVersions()
        {
            _ = SettingDatabase.WasCreatedThisRun;

            var found = SchemaVersionLedger.ReadVersions();
            if (found.Count == 0) return (1, 1);
            return (found.Min(), found.Max());
        }

        /// <summary>
        /// 无升级要做时，把各库版本记录补齐到目标版本，消除历史遗留的不一致。
        /// </summary>
        private static void AlignSchemaVersionRecords(int version) => SchemaVersionLedger.AlignRecords(version);

        #endregion
    }
}
