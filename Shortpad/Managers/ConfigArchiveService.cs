using Shortpad.Helpers.Common;
using System.Data.SQLite;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Shortpad.Managers
{
    /// <summary>
    /// 带版本与校验的配置备份格式：
    /// manifest.json 记录格式版本与每个数据文件的 SHA-256；Database、Images、ExtensionData
    /// 下的文件按相对路径打包。数据库中的本机数据根路径在导出时替换为占位符，
    /// 导入时再替换成当前数据根，保证备份可以换机迁移。
    /// </summary>
    internal static class ConfigArchiveService
    {
        internal const string FormatName = "shortpad-config";
        internal const int CurrentFormatVersion = 1;
        internal const string ManifestFileName = "manifest.json";
        internal const string DataRootToken = "{SHORTPAD_DATA}";
        internal const int CurrentSchemaVersion = 3;

        private const string PendingRootName = ".pending-restore";
        private const string MarkerFileName = "pending.json";
        private const long MaxManifestBytes = 8 * 1024 * 1024;
        private static readonly string[] ManagedDirectories = { "Images", "ExtensionData", "PluginSettings" };
        private static readonly string[] RequiredDatabases = { "ActionPage.db", "Button.db", "Setting.db" };
        private static readonly string[] SettingTables =
        {
            "Convention", "OpenMainWindow", "BlacklistRule", "BlacklistSetting", "Appearance", "McpSettings"
        };
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };
        private static readonly object ApplyGate = new();

        internal sealed class ConfigArchiveManifest
        {
            public string Format { get; set; } = FormatName;
            public int FormatVersion { get; set; } = CurrentFormatVersion;
            public string AppVersion { get; set; } = string.Empty;
            public DateTimeOffset CreatedAtUtc { get; set; }
            public List<ConfigArchiveFile> Files { get; set; } = new();
        }

        internal sealed class ConfigArchiveFile
        {
            public string Path { get; set; } = string.Empty;
            public long Size { get; set; }
            public string Sha256 { get; set; } = string.Empty;
        }

        internal sealed class PendingConfigImport
        {
            public ConfigArchiveManifest Manifest { get; init; } = new();
            public string StagingDirectory { get; init; } = string.Empty;
            public string DataRoot { get; init; } = string.Empty;
        }

        private sealed class PendingRestoreMarker
        {
            public int FormatVersion { get; set; } = CurrentFormatVersion;
            public string StageFolder { get; set; } = string.Empty;
            public string ArchiveName { get; set; } = string.Empty;
            public DateTimeOffset PreparedAtUtc { get; set; }
        }

        /// <summary>把当前数据导出为单文件配置备份。</summary>
        public static ConfigArchiveManifest Export(string archivePath, string dataRoot, string appVersion)
        {
            if (string.IsNullOrWhiteSpace(archivePath)) throw new ArgumentException("备份文件路径不能为空。", nameof(archivePath));
            if (string.IsNullOrWhiteSpace(dataRoot)) throw new ArgumentException("数据目录不能为空。", nameof(dataRoot));

            string fullDataRoot = Path.GetFullPath(dataRoot);
            string fullArchivePath = Path.GetFullPath(archivePath);
            string archiveDir = Path.GetDirectoryName(fullArchivePath)
                ?? throw new InvalidOperationException("备份文件路径无效。");
            Directory.CreateDirectory(archiveDir);

            string stageRoot = Path.Combine(Path.GetTempPath(), "shortpad-export-" + Guid.NewGuid().ToString("N"));
            string tempArchive = fullArchivePath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(stageRoot);
                string databaseStage = Path.Combine(stageRoot, "Database");
                Directory.CreateDirectory(databaseStage);

                foreach (string database in RequiredDatabases)
                {
                    string source = Path.Combine(fullDataRoot, "Database", database);
                    if (!File.Exists(source))
                        throw new InvalidOperationException($"数据库文件不存在：{source}");
                    CreateConsistentDatabaseCopy(source, Path.Combine(databaseStage, database));
                }

                RewriteDatabasePaths(Path.Combine(databaseStage, "ActionPage.db"), fullDataRoot, DataRootToken);
                RewriteDatabasePaths(Path.Combine(databaseStage, "Button.db"), fullDataRoot, DataRootToken);
                RewriteDatabasePaths(Path.Combine(databaseStage, "Setting.db"), fullDataRoot, DataRootToken);

                foreach (string directory in ManagedDirectories)
                {
                    CopyDirectory(Path.Combine(fullDataRoot, directory), Path.Combine(stageRoot, directory));
                }

                var manifest = BuildManifest(stageRoot, appVersion);
                string manifestPath = Path.Combine(stageRoot, ManifestFileName);
                WriteManifest(manifestPath, manifest);
                if (new FileInfo(manifestPath).Length > MaxManifestBytes)
                    throw new InvalidDataException("备份清单过大，无法导出。");

                using (var stream = new FileStream(tempArchive, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    AddFile(archive, stageRoot, ManifestFileName);
                    foreach (var file in manifest.Files)
                        AddFile(archive, stageRoot, file.Path);
                }

                File.Move(tempArchive, fullArchivePath, overwrite: true);
                return manifest;
            }
            finally
            {
                TryDeleteDirectory(stageRoot);
                TryDeleteFile(tempArchive);
            }
        }

        /// <summary>
        /// 校验并解压备份到待恢复目录。调用方确认后调用 <see cref="PersistPendingImport"/>，
        /// 下一次启动时由 <see cref="ApplyPendingRestoreIfAny"/> 原子替换数据目录。
        /// </summary>
        public static PendingConfigImport PrepareImport(string archivePath, string dataRoot)
        {
            if (string.IsNullOrWhiteSpace(archivePath)) throw new ArgumentException("备份文件路径不能为空。", nameof(archivePath));
            if (string.IsNullOrWhiteSpace(dataRoot)) throw new ArgumentException("数据目录不能为空。", nameof(dataRoot));
            if (!File.Exists(archivePath)) throw new InvalidDataException("找不到备份文件。");

            string fullDataRoot = Path.GetFullPath(dataRoot);
            string pendingRoot = GetPendingRoot(fullDataRoot);
            string stageRoot = Path.Combine(pendingRoot, "stage-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(stageRoot);
                ConfigArchiveManifest manifest;
                using (var stream = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    var manifestEntry = archive.GetEntry(ManifestFileName)
                        ?? throw new InvalidDataException("备份文件缺少 manifest.json。");
                    if (archive.Entries.Count(entry => string.Equals(entry.FullName, ManifestFileName, StringComparison.Ordinal)) != 1)
                        throw new InvalidDataException("备份文件包含重复的 manifest.json。");

                    if (manifestEntry.Length > MaxManifestBytes)
                        throw new InvalidDataException("备份清单过大。");
                    using (var manifestStream = manifestEntry.Open())
                    using (var manifestBytes = new MemoryStream())
                    {
                        try
                        {
                            CopyExactEntry(manifestStream, manifestBytes, manifestEntry.Length);
                            manifestBytes.Position = 0;
                            manifest = JsonSerializer.Deserialize<ConfigArchiveManifest>(manifestBytes, JsonOptions)
                                ?? throw new InvalidDataException("manifest.json 无法解析。");
                        }
                        catch (JsonException ex)
                        {
                            throw new InvalidDataException("manifest.json 无法解析。", ex);
                        }
                    }

                    ValidateManifestShape(manifest);
                    var expected = manifest.Files.ToDictionary(file => file.Path, StringComparer.OrdinalIgnoreCase);
                    var extracted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var entry in archive.Entries)
                    {
                        if (string.Equals(entry.FullName, ManifestFileName, StringComparison.Ordinal)) continue;
                        if (entry.FullName.EndsWith('/')) continue;

                        string normalized = NormalizeRelativePath(entry.FullName, requireAllowedPrefix: true);
                        if (!expected.TryGetValue(normalized, out var expectedFile))
                            throw new InvalidDataException($"备份文件包含未在清单中的文件：{normalized}");
                        if (!extracted.Add(normalized))
                            throw new InvalidDataException($"备份文件包含重复文件：{normalized}");
                        if (entry.Length != expectedFile.Size)
                            throw new InvalidDataException($"文件大小与清单不一致：{normalized}");

                        string destination = GetSafeDestinationPath(stageRoot, normalized);
                        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                        using (var input = entry.Open())
                        using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            CopyExactEntry(input, output, expectedFile.Size);
                        }

                        if (new FileInfo(destination).Length != expectedFile.Size)
                            throw new InvalidDataException($"文件大小与清单不一致：{normalized}");
                        if (!VerifyHash(destination, expectedFile.Sha256))
                            throw new InvalidDataException($"文件校验失败：{normalized}");
                    }

                    foreach (string required in RequiredDatabases)
                    {
                        if (!extracted.Contains("Database/" + required))
                            throw new InvalidDataException($"备份文件缺少数据库：Database/{required}");
                    }
                }

                ValidateStagedData(stageRoot, manifest);
                WriteManifest(Path.Combine(stageRoot, ManifestFileName), manifest);
                return new PendingConfigImport { Manifest = manifest, StagingDirectory = stageRoot, DataRoot = fullDataRoot };
            }
            catch
            {
                TryDeleteDirectory(stageRoot);
                throw;
            }
        }

        /// <summary>提交待恢复标记；下一次启动生效。</summary>
        public static void PersistPendingImport(PendingConfigImport pending)
        {
            if (pending == null) throw new ArgumentNullException(nameof(pending));
            lock (ApplyGate) PersistPendingImportLocked(pending);
        }

        private static void PersistPendingImportLocked(PendingConfigImport pending)
        {
            string pendingRoot = GetPendingRoot(pending.DataRoot);
            string stageFolder = Path.GetFileName(pending.StagingDirectory);
            if (!IsStageFolder(stageFolder) || !string.Equals(Path.GetFullPath(pending.StagingDirectory),
                Path.GetFullPath(Path.Combine(pendingRoot, stageFolder)), StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(pending.StagingDirectory))
                throw new InvalidOperationException("待恢复目录无效。");

            Directory.CreateDirectory(pendingRoot);
            var marker = new PendingRestoreMarker
            {
                FormatVersion = CurrentFormatVersion,
                StageFolder = stageFolder,
                ArchiveName = Path.GetFileName(pending.StagingDirectory),
                PreparedAtUtc = DateTimeOffset.UtcNow
            };
            string markerPath = Path.Combine(pendingRoot, MarkerFileName);
            string tempMarker = markerPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(tempMarker, JsonSerializer.SerializeToUtf8Bytes(marker, JsonOptions));
                File.Move(tempMarker, markerPath, overwrite: true);
            }
            finally { TryDeleteFile(tempMarker); }
        }

        private static bool IsStageFolder(string? name) => name != null && name.StartsWith("stage-", StringComparison.Ordinal)
            && Guid.TryParseExact(name[6..], "N", out _);

        private static void CleanupRestore(string pendingRoot, string stagingRoot)
        {
            TryDeleteDirectory(stagingRoot);
            TryDeleteFile(Path.Combine(pendingRoot, MarkerFileName));
            // Preserve unrelated stages and any rollback data requiring recovery.
            try { Directory.Delete(pendingRoot, recursive: false); } catch { }
        }

        /// <summary>用户取消导入时清理临时解压内容。</summary>
        public static void DiscardPendingImport(PendingConfigImport pending)
        {
            if (pending == null) return;
            string name = Path.GetFileName(pending.StagingDirectory);
            if (IsStageFolder(name) && string.Equals(Path.GetFullPath(pending.StagingDirectory),
                Path.GetFullPath(Path.Combine(GetPendingRoot(pending.DataRoot), name)), StringComparison.OrdinalIgnoreCase))
                TryDeleteDirectory(pending.StagingDirectory);
        }

        /// <summary>
        /// 启动时应用待恢复的配置。校验失败或替换失败都会保留/恢复原数据；
        /// 该方法不抛出异常，失败原因写入 AppLog。
        /// </summary>
        public static bool ApplyPendingRestoreIfAny(string dataRoot)
        {
            lock (ApplyGate)
            {
                string fullDataRoot = Path.GetFullPath(dataRoot);
                string pendingRoot = GetPendingRoot(fullDataRoot);
                string markerPath = Path.Combine(pendingRoot, MarkerFileName);
                if (!File.Exists(markerPath)) return true;

                try
                {
                    PendingRestoreMarker marker;
                    try
                    {
                        marker = JsonSerializer.Deserialize<PendingRestoreMarker>(
                            File.ReadAllBytes(markerPath), JsonOptions)
                            ?? throw new InvalidDataException("待恢复标记无法解析。");
                    }
                    catch (JsonException ex)
                    {
                        throw new InvalidDataException("待恢复标记无法解析。", ex);
                    }

                    if (marker.FormatVersion != CurrentFormatVersion)
                        throw new InvalidDataException($"不支持的待恢复格式版本：{marker.FormatVersion}");
                    if (!IsStageFolder(marker.StageFolder))
                        throw new InvalidDataException("待恢复标记中的目录无效。");

                    string stagingRoot = Path.Combine(pendingRoot, marker.StageFolder);
                    string manifestPath = Path.Combine(stagingRoot, ManifestFileName);
                    if (!File.Exists(manifestPath)) throw new InvalidDataException("待恢复目录缺少 manifest.json。");
                    var manifest = ReadManifest(manifestPath);
                    ValidateManifestShape(manifest);
                    ValidateStagedData(stagingRoot, manifest);

                    // 校验通过后才改写数据库中的占位路径；之后再移动，缩小半完成窗口。
                    RewriteDatabasePaths(Path.Combine(stagingRoot, "Database", "ActionPage.db"), DataRootToken, fullDataRoot);
                    RewriteDatabasePaths(Path.Combine(stagingRoot, "Database", "Button.db"), DataRootToken, fullDataRoot);
                    RewriteDatabasePaths(Path.Combine(stagingRoot, "Database", "Setting.db"), DataRootToken, fullDataRoot);

                    if (!TrySwapManagedDirectories(stagingRoot, fullDataRoot, pendingRoot, out bool rollbackOk))
                    {
                        if (rollbackOk) CleanupRestore(pendingRoot, stagingRoot);
                        else AppLog.Error($"配置恢复失败且回滚未完成，备份保留在：{pendingRoot}");
                        return false;
                    }

                    CleanupRestore(pendingRoot, stagingRoot);
                    AppLog.Info($"已恢复配置备份（格式 v{manifest.FormatVersion}，{manifest.Files.Count} 个文件）");
                    return true;
                }
                catch (Exception ex)
                {
                    AppLog.Error("应用待恢复配置失败", ex);
                    return false;
                }
            }
        }

        private static bool TrySwapManagedDirectories(string stagingRoot, string dataRoot, string pendingRoot, out bool rollbackOk)
        {
            rollbackOk = true;
            string rollbackRoot = Path.Combine(pendingRoot, "rollback-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(rollbackRoot);
            string[] directories = { "Database", "Images", "ExtensionData", "PluginSettings" };
            var oldMoved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var newPlaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var emptyCreated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                SQLiteConnection.ClearAllPools();
                foreach (string directory in directories)
                {
                    // 旧备份没有插件启用状态时保留本机状态，避免意外启用插件。
                    if (directory == "PluginSettings" && !Directory.Exists(Path.Combine(stagingRoot, directory)))
                        continue;
                    string target = Path.Combine(dataRoot, directory);
                    if (File.Exists(target))
                        throw new IOException($"目标路径是文件，无法替换：{target}");

                    if (Directory.Exists(target))
                    {
                        Directory.Move(target, Path.Combine(rollbackRoot, directory));
                        oldMoved.Add(directory);
                    }

                    string staged = Path.Combine(stagingRoot, directory);
                    if (Directory.Exists(staged))
                    {
                        Directory.Move(staged, target);
                        newPlaced.Add(directory);
                    }
                    else
                    {
                        Directory.CreateDirectory(target);
                        emptyCreated.Add(directory);
                    }
                }

                TryDeleteDirectory(rollbackRoot);
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("替换配置数据失败，正在回滚", ex);
                rollbackOk = true;
                foreach (string directory in directories)
                {
                    string target = Path.Combine(dataRoot, directory);
                    if (newPlaced.Contains(directory) || emptyCreated.Contains(directory))
                    {
                        try
                        {
                            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
                        }
                        catch (Exception rollbackEx)
                        {
                            rollbackOk = false;
                            AppLog.Error($"回滚时删除新目录失败：{directory}", rollbackEx);
                        }
                    }
                }

                foreach (string directory in oldMoved)
                {
                    string backup = Path.Combine(rollbackRoot, directory);
                    string target = Path.Combine(dataRoot, directory);
                    try
                    {
                        if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
                        Directory.Move(backup, target);
                    }
                    catch (Exception rollbackEx)
                    {
                        rollbackOk = false;
                        AppLog.Error($"回滚时恢复原目录失败：{directory}", rollbackEx);
                    }
                }

                if (rollbackOk) TryDeleteDirectory(rollbackRoot);
                return false;
            }
        }

        private static ConfigArchiveManifest BuildManifest(string stageRoot, string appVersion)
        {
            var files = new List<ConfigArchiveFile>();
            foreach (string file in Directory.EnumerateFiles(stageRoot, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(stageRoot, file).Replace('\\', '/');
                if (string.Equals(relative, ManifestFileName, StringComparison.Ordinal)) continue;
                var info = new FileInfo(file);
                files.Add(new ConfigArchiveFile
                {
                    Path = relative,
                    Size = info.Length,
                    Sha256 = ComputeHash(file)
                });
            }

            files.Sort((left, right) => StringComparer.Ordinal.Compare(left.Path, right.Path));
            return new ConfigArchiveManifest
            {
                Format = FormatName,
                FormatVersion = CurrentFormatVersion,
                AppVersion = appVersion ?? string.Empty,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                Files = files
            };
        }

        internal static void CopyExactEntry(Stream input, Stream output, long size)
        {
            if (size < 0) throw new InvalidDataException("备份条目大小无效。");
            byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(81920);
            try
            {
                long remaining = size;
                while (remaining > 0)
                {
                    int read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (read == 0) throw new InvalidDataException("备份条目提前结束。");
                    output.Write(buffer, 0, read);
                    remaining -= read;
                }
                if (input.ReadByte() != -1) throw new InvalidDataException("备份条目超过声明大小。");
            }
            finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
        }

        private static void ValidateManifestShape(ConfigArchiveManifest manifest)
        {
            if (manifest == null) throw new InvalidDataException("manifest.json 为空。");
            if (!string.Equals(manifest.Format, FormatName, StringComparison.Ordinal))
                throw new InvalidDataException($"不支持的配置备份格式：{manifest.Format}");
            if (manifest.FormatVersion != CurrentFormatVersion)
                throw new InvalidDataException($"不支持的配置备份格式版本：{manifest.FormatVersion}（当前支持 {CurrentFormatVersion}）");
            if (manifest.Files == null || manifest.Files.Count == 0)
                throw new InvalidDataException("清单中没有文件。");

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in manifest.Files)
            {
                if (file == null) throw new InvalidDataException("清单包含空文件项。");
                string path = NormalizeRelativePath(file.Path, requireAllowedPrefix: true);
                file.Path = path;
                if (!seen.Add(path)) throw new InvalidDataException($"清单包含重复文件：{path}");
                if (file.Size < 0) throw new InvalidDataException($"清单文件大小无效：{path}");
                try { Convert.FromHexString(file.Sha256 ?? string.Empty); }
                catch (FormatException) { throw new InvalidDataException($"清单校验值无效：{path}"); }
                if (file.Sha256?.Length != 64) throw new InvalidDataException($"清单校验值长度无效：{path}");
            }

            foreach (string database in RequiredDatabases)
            {
                if (!seen.Contains("Database/" + database))
                    throw new InvalidDataException($"清单缺少数据库：Database/{database}");
            }
        }

        private static void ValidateStagedData(string stageRoot, ConfigArchiveManifest manifest)
        {
            var expected = manifest.Files.ToDictionary(file => file.Path, StringComparer.OrdinalIgnoreCase);
            foreach (var file in manifest.Files)
            {
                string path = GetSafeDestinationPath(stageRoot, file.Path);
                if (!File.Exists(path))
                    throw new InvalidDataException($"待恢复文件缺失：{file.Path}");
                var info = new FileInfo(path);
                if (info.Length != file.Size || !VerifyHash(path, file.Sha256))
                    throw new InvalidDataException($"待恢复文件校验失败：{file.Path}");
            }

            foreach (string file in Directory.EnumerateFiles(stageRoot, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(stageRoot, file).Replace('\\', '/');
                if (string.Equals(relative, ManifestFileName, StringComparison.Ordinal)) continue;
                if (!expected.ContainsKey(relative))
                    throw new InvalidDataException($"待恢复目录包含未在清单中的文件：{relative}");
            }

            ValidateDatabase(Path.Combine(stageRoot, "Database", "ActionPage.db"), "ActionPage.db", new[] { "Scenes" });
            ValidateDatabase(Path.Combine(stageRoot, "Database", "Button.db"), "Button.db", Array.Empty<string>());
            ValidateDatabase(Path.Combine(stageRoot, "Database", "Setting.db"), "Setting.db", SettingTables);
        }

        private static void ValidateDatabase(string path, string name, IReadOnlyList<string> requiredTables)
        {
            try
            {
                using var connection = new SQLiteConnection($"Data Source={path};Pooling=false;");
                connection.Open();
                using (var integrity = new SQLiteCommand("PRAGMA integrity_check;", connection))
                using (var reader = integrity.ExecuteReader())
                {
                    bool any = false;
                    while (reader.Read())
                    {
                        any = true;
                        if (!string.Equals(reader.GetString(0), "ok", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException($"数据库完整性校验失败：{name}");
                    }
                    if (!any) throw new InvalidDataException($"数据库完整性校验失败：{name}");
                }

                foreach (string table in requiredTables)
                {
                    if (!HasTable(connection, table))
                        throw new InvalidDataException($"数据库缺少数据表：{name} / {table}");
                }

                if (HasTable(connection, "SchemaVersion"))
                {
                    using var versionCommand = new SQLiteCommand(
                        "SELECT Version FROM SchemaVersion WHERE Id = 1;", connection);
                    object? version = versionCommand.ExecuteScalar();
                    if (version != null && version != DBNull.Value
                        && Convert.ToInt32(version) > CurrentSchemaVersion)
                        throw new InvalidDataException($"数据库版本高于当前程序支持：{name}");
                }
            }
            catch (InvalidDataException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidDataException($"数据库无法读取：{name}", ex);
            }
        }

        private static bool HasTable(SQLiteConnection connection, string table)
        {
            using var command = new SQLiteCommand(
                "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = @name;", connection);
            command.Parameters.AddWithValue("@name", table);
            return command.ExecuteScalar() != null;
        }

        private static void RewriteDatabasePaths(string databasePath, string oldRoot, string newRoot)
        {
            string oldValue = oldRoot == DataRootToken ? DataRootToken : NormalizeRoot(oldRoot);
            string newValue = newRoot == DataRootToken ? DataRootToken : NormalizeRoot(newRoot);
            using var connection = new SQLiteConnection($"Data Source={databasePath};Pooling=false;");
            connection.Open();
            using var transaction = connection.BeginTransaction();
            switch (Path.GetFileName(databasePath))
            {
                case "Button.db":
                    foreach (string table in GetTables(connection))
                    {
                        if (!HasColumn(connection, table, "ImagePath")) continue;
                        RewriteColumn(connection, transaction, table, "ImagePath", oldValue, newValue);
                    }
                    break;
                case "ActionPage.db":
                    RewriteColumn(connection, transaction, "Scenes", "SceneIconPath", oldValue, newValue);
                    break;
                case "Setting.db":
                    RewriteColumn(connection, transaction, "Appearance", "BackgroundImagePath", oldValue, newValue);
                    RewriteColumn(connection, transaction, "Convention", "TrayIconPathRunning", oldValue, newValue);
                    RewriteColumn(connection, transaction, "Convention", "TrayIconPathPaused", oldValue, newValue);
                    break;
            }
            transaction.Commit();
        }

        private static IEnumerable<string> GetTables(SQLiteConnection connection)
        {
            var tables = new List<string>();
            using var command = new SQLiteCommand(
                "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read()) tables.Add(reader.GetString(0));
            return tables;
        }

        private static bool HasColumn(SQLiteConnection connection, string table, string column)
        {
            using var command = new SQLiteCommand($"PRAGMA table_info({QuoteIdentifier(table)});", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static void RewriteColumn(
            SQLiteConnection connection, SQLiteTransaction transaction,
            string table, string column, string oldRoot, string newRoot)
        {
            if (!HasTable(connection, table)) return;
            string quotedColumn = QuoteIdentifier(column);
            string sql = $"UPDATE {QuoteIdentifier(table)} SET {quotedColumn} = " +
                         $"@New || substr({quotedColumn}, length(@Old) + 1) " +
                         $"WHERE {quotedColumn} IS NOT NULL " +
                         $"AND lower(substr({quotedColumn}, 1, length(@Old))) = lower(@Old);";
            using var command = new SQLiteCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("@Old", oldRoot);
            command.Parameters.AddWithValue("@New", newRoot);
            command.ExecuteNonQuery();
        }

        private static string NormalizeRoot(string root)
        {
            string full = Path.GetFullPath(root);
            if (full.Length > 3) full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return full;
        }

        private static string QuoteIdentifier(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

        private static void CreateConsistentDatabaseCopy(string source, string destination)
        {
            using var connection = new SQLiteConnection($"Data Source={source};Pooling=false;");
            connection.Open();
            using var command = new SQLiteCommand("VACUUM INTO @target;", connection);
            command.Parameters.AddWithValue("@target", destination);
            command.ExecuteNonQuery();
        }

        private static void CopyDirectory(string source, string destination)
        {
            if (!Directory.Exists(source)) return;
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(source, file);
                string target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }

        private static void AddFile(ZipArchive archive, string stageRoot, string relativePath)
        {
            string source = Path.Combine(stageRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
            archive.CreateEntryFromFile(source, relativePath, CompressionLevel.Optimal);
        }

        private static ConfigArchiveManifest ReadManifest(string path)
        {
            try
            {
                return JsonSerializer.Deserialize<ConfigArchiveManifest>(File.ReadAllBytes(path), JsonOptions)
                    ?? throw new InvalidDataException("manifest.json 无法解析。");
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("manifest.json 无法解析。", ex);
            }
        }

        private static void WriteManifest(string path, ConfigArchiveManifest manifest)
            => File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions));

        private static string NormalizeRelativePath(string path, bool requireAllowedPrefix)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("备份文件包含空路径。");
            if (path.Contains('\\') || path.StartsWith('/') || path.Contains(':'))
                throw new InvalidDataException($"备份文件路径不安全：{path}");
            string[] parts = path.Split('/');
            if (parts.Any(part => part.Length == 0 || part == "." || part == ".."))
                throw new InvalidDataException($"备份文件路径不安全：{path}");
            if (requireAllowedPrefix)
            {
                string top = parts[0];
                if (top != "Database" && top != "Images" && top != "ExtensionData" && top != "PluginSettings")
                    throw new InvalidDataException($"备份文件包含不允许的目录：{path}");
                if (top == "Database" && (parts.Length != 2 || !RequiredDatabases.Contains(parts[1])))
                    throw new InvalidDataException($"备份文件包含不允许的数据库文件：{path}");
                if (top != "Database" && parts.Length < 2)
                    throw new InvalidDataException($"备份文件路径无效：{path}");
            }
            return string.Join("/", parts);
        }

        private static string GetSafeDestinationPath(string root, string relativePath)
        {
            string fullRoot = Path.GetFullPath(root);
            string destination = Path.GetFullPath(Path.Combine(fullRoot,
                relativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!destination.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"备份文件路径越界：{relativePath}");
            return destination;
        }

        private static string GetPendingRoot(string dataRoot) => Path.Combine(dataRoot, PendingRootName);

        private static string ComputeHash(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream));
        }

        private static bool VerifyHash(string path, string expected)
            => string.Equals(ComputeHash(path), expected, StringComparison.OrdinalIgnoreCase);

        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); }
            catch { }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { }
        }
    }
}
