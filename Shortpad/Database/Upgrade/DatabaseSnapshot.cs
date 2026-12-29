using Shortpad.Helpers.Platform;
using System.Data.SQLite;
using System.IO;

namespace Shortpad.Database.Upgrade
{
    /// <summary>
    /// 升级期间使用的数据库快照。快照通过 VACUUM INTO 生成，
    /// 会把 WAL 中尚未 checkpoint 的内容一并写入，避免直接复制 .db 文件得到撕裂的副本。
    /// </summary>
    internal sealed class DatabaseSnapshot
    {
        private const string BackupFolderName = "Backups";

        private readonly string _databaseFolder;

        private DatabaseSnapshot(string databaseFolder, string folder, IReadOnlyList<string> files)
        {
            _databaseFolder = databaseFolder;
            Folder = folder;
            Files = files;
        }

        /// <summary>快照目录（位于 Database\Backups 下）</summary>
        public string Folder { get; }

        /// <summary>快照中包含的数据库文件</summary>
        public IReadOnlyList<string> Files { get; }

        /// <summary>
        /// 为应用数据目录下的指定数据库创建一致性快照。
        /// 任一文件无法生成一致副本时抛出，让升级流程在动手前中止。
        /// </summary>
        public static DatabaseSnapshot Create(IEnumerable<string> databaseFiles)
            => Create(AppPathHelper.DatabaseFolder, databaseFiles, DateTime.Now);

        /// <summary>指定数据库目录与时间戳创建快照，便于测试隔离到临时目录。</summary>
        internal static DatabaseSnapshot Create(string databaseFolder, IEnumerable<string> databaseFiles, DateTime timestamp)
        {
            string folder = Path.Combine(databaseFolder, BackupFolderName,
                $"snapshot-{timestamp:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder);

            var files = new List<string>();
            try
            {
                foreach (string fileName in databaseFiles)
                {
                    string source = Path.Combine(databaseFolder, fileName);
                    if (!File.Exists(source)) continue;

                    CreateConsistentCopy(source, Path.Combine(folder, fileName));
                    files.Add(fileName);
                }
            }
            catch
            {
                try { Directory.Delete(folder, recursive: true); } catch { }
                throw;
            }

            return new DatabaseSnapshot(databaseFolder, folder, files);
        }

        /// <summary>
        /// 将快照中的文件写回原位置。仅在升级失败时调用。
        /// 顺序很关键：先清空连接池并删除 WAL/SHM，再回写主文件，
        /// 否则残留的 WAL 会在下次打开时覆盖已恢复的数据。
        /// </summary>
        public bool Restore()
        {
            SQLiteConnection.ClearAllPools();

            bool ok = true;
            foreach (string fileName in Files)
            {
                string backup = Path.Combine(Folder, fileName);
                string target = Path.Combine(_databaseFolder, fileName);
                if (!File.Exists(backup)) { ok = false; continue; }

                if (!DeleteSidecarFiles(fileName)) { ok = false; continue; }
                if (!TryCopyWithRetry(backup, target)) ok = false;
            }

            return ok;
        }

        /// <summary>
        /// 连接池释放文件句柄存在延迟，直接复制可能被拒绝，因此做有限次重试。
        /// </summary>
        private static bool TryCopyWithRetry(string source, string target, int attempts = 5)
        {
            for (int attempt = 1; attempt <= attempts; attempt++)
            {
                try
                {
                    File.Copy(source, target, overwrite: true);
                    return true;
                }
                catch (IOException) when (attempt < attempts)
                {
                    Thread.Sleep(100 * attempt);
                }
                catch (UnauthorizedAccessException) when (attempt < attempts)
                {
                    Thread.Sleep(100 * attempt);
                }
            }

            try
            {
                File.Copy(source, target, overwrite: true);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void Delete()
        {
            try { Directory.Delete(Folder, recursive: true); }
            catch { }
        }

        internal static void CreateConsistentCopy(string source, string target)
        {
            var options = new SQLiteConnectionStringBuilder { DataSource = source, Pooling = false };
            using var connection = new SQLiteConnection(options.ConnectionString);
            connection.Open();
            using var command = new SQLiteCommand("VACUUM INTO @target;", connection);
            command.Parameters.AddWithValue("@target", target);
            command.ExecuteNonQuery();
        }

        /// <summary>
        /// 还原主文件前必须清掉旧的 WAL/SHM，否则它们会覆盖刚恢复的数据。
        /// </summary>
        private bool DeleteSidecarFiles(string fileName)
        {
            bool ok = true;
            foreach (string suffix in new[] { "-wal", "-shm" })
            {
                string path = Path.Combine(_databaseFolder, fileName + suffix);
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                }
                catch (IOException) { ok = false; }
                catch (UnauthorizedAccessException) { ok = false; }
            }
            return ok;
        }
    }
}
