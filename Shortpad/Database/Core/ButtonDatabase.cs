using Shortpad.Contracts.Models;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.Common;
using Shortpad.Database.Core;
using System.Windows.Input;
using System.Data.SQLite;
using Shortpad.Managers;
using System.Text.Json;
using Shortpad.Models;
using System.IO;

namespace Shortpad.Database.Core
{
    public class ButtonDatabase
    {
        /// <summary>
        /// 打开数据库连接
        /// </summary>
        public SQLiteConnection OpenConnection() => DatabaseHelper.OpenConnection("Button.db");

        public ButtonDatabase()
        {
            DatabaseHelper.EnsureDatabaseDirectoryExists(); // 确保数据库目录存在
            string dbFilePath = Path.Combine(AppPathHelper.DatabaseFolder, "Button.db"); // 设置数据库文件路径
            if (!File.Exists(dbFilePath))
            {
                SQLiteConnection.CreateFile(dbFilePath); // 创建数据库文件
                CreateButtonTable("_global"); // 创建全局表格
                CreateButtonTable("common"); // 创建通用表格
            }
        }

        /// <summary>
        /// 解析标识符
        /// </summary>
        public static string QuoteIdentifier(string tableName)
        {
            if (string.IsNullOrWhiteSpace(tableName))
                throw new ArgumentException("表名不能为空", nameof(tableName));

            return "\"" + tableName.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>
        /// 创建Button表格
        /// </summary>
        /// <param name="tableName"> 要创建的表格名称 </param>
        public void CreateButtonTable(string tableName)
        {
            using var connection = OpenConnection();
            string quotedTable = QuoteIdentifier(tableName);
            string createTableQuery = $@"CREATE TABLE IF NOT EXISTS {quotedTable}
                (
                    ButtonID INTEGER PRIMARY KEY,
                    Title TEXT,
                    Location TEXT,
                    ImagePath TEXT,
                    Data1 TEXT,
                    Data2 TEXT,
                    Data3 TEXT,
                    Description TEXT,
                    CreateTime DATETIME,
                    LatestEditTime DATETIME,
                    ActionType TEXT,
                    UsedTimes INTEGER,
                    ActionUid TEXT NOT NULL DEFAULT (lower(hex(randomblob(16))))
                );";
            using var command = new SQLiteCommand(createTableQuery, connection);
            command.ExecuteNonQuery();
            Services.Search.WindowsSearchService.InvalidateActions();
        }

        /// <summary>
        /// 获取数据库中所有“按钮表”的表名。
        /// 不能直接取 sqlite_master 里的全部表：同一个库里还放着 SchemaVersion 这类
        /// 结构管理表（数据库升级时写入），它们的列结构与按钮表完全不同，
        /// 拿去做 SELECT ... WHERE Title LIKE 会直接抛 "no such column: Title"。
        /// 这里按按钮表的必需列来筛选，避免把非按钮表当成动作表使用。
        /// </summary>
        public List<string> GetAllTableNames()
        {
            using var connection = OpenConnection();
            return GetAllTableNames(connection, CancellationToken.None);
        }

        private static List<string> GetAllTableNames(SQLiteConnection connection, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidates = new List<string>();
            using (var command = new SQLiteCommand("SELECT name FROM sqlite_master WHERE type='table';", connection)) // 创建命令对象
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    candidates.Add(reader.GetString(0)); // 收集候选表名
                }
            }

            // 先取完表名再逐个筛选，避免在同一个连接上同时挂着两个 reader
            var tableNames = new List<string>();
            foreach (string tableName in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!HasButtonColumns(connection, tableName)) continue; // 跳过结构管理表等非按钮表
                tableNames.Add(tableName); // 添加按钮表名到列表
            }
            return tableNames; // 返回表名列表
        }

        /// <summary>
        /// 判断指定表是否为按钮表：要求存在按钮表的核心列。
        /// SQLite 不支持在 sqlite_master 查询里返回列信息，因此用 PRAGMA 逐个确认。
        /// 这样即便以后新增别的结构管理表也不会受影响。
        /// </summary>
        private static bool HasButtonColumns(SQLiteConnection connection, string tableName)
        {
            var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var command = new SQLiteCommand($"PRAGMA table_info({QuoteIdentifier(tableName)});", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                columns.Add(reader.GetString(1)); // 列名位于第 2 列
            }

            // Title / ButtonID / ActionType 是按钮表读取时必用的列，缺一即不是按钮表
            return columns.Contains("ButtonID") && columns.Contains("Title") && columns.Contains("ActionType");
        }

        /// <summary>
        /// 通过ButtonID从对应表中获取数据
        /// </summary>
        /// <param name="buttonID"> 要获取数据的ButtonID </param>
        public ButtonData GetButtonDataByID(int buttonID, string tableName)
        {
            using var connection = OpenConnection();
            return GetButtonDataByID(buttonID, tableName, connection, null);
        }

        private static ButtonData GetButtonDataByID(int buttonID, string tableName, SQLiteConnection connection, SQLiteTransaction? transaction)
        {
            string quotedTable = QuoteIdentifier(tableName);
            using var command = new SQLiteCommand($"SELECT * FROM {quotedTable} WHERE ButtonID = @ButtonID", connection, transaction);
            command.Parameters.AddWithValue("@ButtonID", buttonID);
            using var reader = command.ExecuteReader();
            if (reader.Read())
            {
                return ButtonDataHelper.FromReader(reader);
            }
            return null;
        }

        /// <summary>
        /// 更新对应表中的动作数据
        /// </summary>
        /// <param name="buttonData"> 要更新的动作数据 </param>
        public void UpdateAction(ButtonData buttonData, string tableName)
        {
            using var connection = OpenConnection();
            using var transaction = connection.BeginTransaction();

            buttonData.LatestEditTime = DateTime.Now;
            UtilityInsertOrReplace(connection, transaction, buttonData, tableName);
            transaction.Commit();
            Services.Search.WindowsSearchService.InvalidateActions();

            try
            {
                new ActionPageDatabase().UpdateActionPageLastEditTime(tableName, buttonData.ButtonID / 100);
            }
            catch (Exception ex)
            {
                AppLog.Warn("更新动作页编辑时间失败：" + ex.GetType().Name);
            }
        }

        internal bool TryInsertActionIntoEmptySlot(ButtonData data, string table)
        {
            using var connection = OpenConnection();
            using var transaction = connection.BeginTransaction();
            if (UtilityInsertOrReplace(connection, transaction, data, table, overwrite: false) != 1) return false;
            transaction.Commit();
            Services.Search.WindowsSearchService.InvalidateActions();
            return true;
        }

        // 写事务与 INSERT OR IGNORE 可避免覆盖选择器展示后
        // 已被修改的槽位。
        internal string TryInsertFileAction(ButtonData data, string table)
        {
            using var connection = OpenConnection();
            using var transaction = connection.BeginTransaction();
            string quoted = QuoteIdentifier(table);
            using (var duplicate = new SQLiteCommand(
                $"SELECT 1 FROM {quoted} WHERE Title = @title COLLATE NOCASE OR Location = @path COLLATE NOCASE LIMIT 1",
                connection, transaction))
            {
                duplicate.Parameters.AddWithValue("@title", data.Title);
                duplicate.Parameters.AddWithValue("@path", data.Location);
                if (duplicate.ExecuteScalar() != null) return "duplicate";
            }
            if (UtilityInsertOrReplace(connection, transaction, data, table, overwrite: false) != 1)
                return "occupied";
            transaction.Commit();
            Services.Search.WindowsSearchService.InvalidateActions();
            return "saved";
        }

        /// <summary>
        /// 通过Button前缀读取对应表格中所有ButtonData
        /// </summary>
        /// <param name="tableName"> Button前缀 </param>
        public List<ButtonData> GetButtonDataByTableName(string tableName)
        {
            var buttonDataList = new List<ButtonData>();
            using var connection = OpenConnection();
            string quotedTable = QuoteIdentifier(tableName);
            using var command = new SQLiteCommand($"SELECT * FROM {quotedTable}", connection);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                buttonDataList.Add(ButtonDataHelper.FromReader(reader));
            }
            return buttonDataList;
        }

        /// <summary>
        /// 删除按钮数据表
        /// </summary>
        /// <param name="tableName"> 要删除的表名 </param>
        public void DeleteButtonTable(string tableName)
        {
            using var connection = OpenConnection();
            string quotedTable = QuoteIdentifier(tableName);
            using var command = new SQLiteCommand($"DROP TABLE IF EXISTS {quotedTable}", connection);
            command.ExecuteNonQuery();
            Services.Search.WindowsSearchService.InvalidateActions();
        }

        /// <summary>
        /// 删除一整页的按钮
        /// </summary>
        /// <param name="tableName"> 要删除的表名 </param>
        /// <param name="pageIndex"> 页码 </param>
        public void DeletePageOfButtons(string tableName, int pageIndex)
        {
            if (!TableExists(tableName)) return;
            using var connection = OpenConnection();
            using var transaction = connection.BeginTransaction();
            string quotedTable = QuoteIdentifier(tableName);
            List<ButtonData> allButtons = GetButtonDataByTableName(tableName);
            var currentButtonIDs = allButtons
                .Where(b => b.ButtonID / 100 == pageIndex)
                .Select(b => b.ButtonID)
                .ToList();
            if (currentButtonIDs.Count > 0)
            {
                string ids = string.Join(",", currentButtonIDs);
                using var delCmd = new SQLiteCommand($"DELETE FROM {quotedTable} WHERE ButtonID IN ({ids})", connection, transaction);
                delCmd.ExecuteNonQuery();
            }

            var subsequentButtons = allButtons
                .Where(b => b.ButtonID / 100 > pageIndex)
                .ToList();
            foreach (var button in subsequentButtons)
            {
                int page = button.ButtonID / 100;
                int bcPart = button.ButtonID % 100;
                int newButtonID = (page - 1) * 100 + bcPart;
                UpdateButtonID(connection, tableName, button.ButtonID, newButtonID);
            }
            transaction.Commit();
            Services.Search.WindowsSearchService.InvalidateActions();
        }

        /// <summary>
        /// 更新按钮的页码编号
        /// </summary>
        /// <param name="connection">数据库连接</param>
        /// <param name="buttonID">原 ButtonID </param>
        /// <param name="pageIndex">原页码</param>
        private int UpdateButtonPageNumber(SQLiteConnection connection, int buttonID, int pageIndex)
        {
            int page = buttonID / 100; // 原页码
            int bcPart = buttonID % 100; // 目标 ID 的 B 和 C 部分
            if (page > pageIndex) page--; // 如果页码大于原页码，则页码减一
            int newButtonID = page * 100 + bcPart; // 新的 ButtonID
            return newButtonID; // 返回新的 ButtonID
        }

        /// <summary>
        /// 删除动作
        /// </summary>
        /// <param name="buttonID">要删除的动作ID</param>
        public void DeleteAction(int buttonID, string tableName, SQLiteConnection connection = null)
        {
            using var ownedConnection = connection == null ? OpenConnection() : null;
            connection ??= ownedConnection!;

            using var transaction = connection.BeginTransaction();
            DeleteAction(buttonID, tableName, connection, transaction, updatePageTime: false);
            transaction.Commit();
            Services.Search.WindowsSearchService.InvalidateActions();

            var db3 = new ActionPageDatabase();
            db3.UpdateActionPageLastEditTime(tableName, buttonID / 100);
        }

        /// <summary>
        /// 在调用方的事务内删除动作，不自行提交，也不刷新动作页时间戳。
        /// </summary>
        private void DeleteAction(int buttonID, string tableName, SQLiteConnection connection,
            SQLiteTransaction transaction, bool updatePageTime)
        {
            string quotedTable = QuoteIdentifier(tableName);
            using var command = new SQLiteCommand(
                $"DELETE FROM {quotedTable} WHERE ButtonID = @ButtonID", connection, transaction);
            command.Parameters.AddWithValue("@ButtonID", buttonID);
            command.ExecuteNonQuery();

            if (updatePageTime)
            {
                var db3 = new ActionPageDatabase();
                db3.UpdateActionPageLastEditTime(tableName, buttonID / 100);
            }
        }

        /// <summary>
        /// 在动作之间移动、交换或复制。
        /// <para>普通拖拽：源与目标互换，目标为空则直接移动。</para>
        /// <para>Ctrl 拖拽（<paramref name="copy"/>=true）：保留源动作；目标已有动作时拒绝并返回 false。</para>
        /// 所有写入在同一个事务里完成，失败不会留下半交换的状态。
        /// </summary>
        /// <param name="buttonID1"> 源动作 ID </param>
        /// <param name="tableName1"> 源表名 </param>
        /// <param name="buttonID2"> 目标动作 ID </param>
        /// <param name="tableName2"> 目标表名 </param>
        /// <param name="copy"> true 表示复制（Ctrl 拖拽），false 表示移动或交换 </param>
        /// <returns> 是否发生了改动；拒绝覆盖或源为空时返回 false </returns>
        public bool ExchangeButtonID(int buttonID1, string tableName1, int buttonID2, string tableName2, bool copy)
        {
            if (buttonID1 == buttonID2 && tableName1 == tableName2) return false;
            using var connection = OpenConnection();
            using var transaction = connection.BeginTransaction();
            var data1 = GetButtonDataByID(buttonID1, tableName1, connection, transaction);
            if (data1 == null) return false; // 源格位为空，没有可移动的内容
            var data2 = GetButtonDataByID(buttonID2, tableName2, connection, transaction);
            bool targetOccupied = data2 != null;

            // 复制不允许覆盖已有动作，保持原样让调用方提示用户
            if (copy && targetOccupied) return false;

            // 先删源，避免与目标 ID 冲突（同表交换时两者 ID 会互换）
            if (!copy)
                DeleteAction(buttonID1, tableName1, connection, transaction, updatePageTime: false);

            if (targetOccupied && !copy)
            {
                DeleteAction(buttonID2, tableName2, connection, transaction, updatePageTime: false);
                data2!.ButtonID = buttonID1;
                data2.LatestEditTime = DateTime.Now;
                UtilityInsertOrReplace(connection, transaction, data2, tableName1);
            }

            if (copy) data1.ActionUid = Guid.NewGuid().ToString("N");
            data1.ButtonID = buttonID2;
            data1.LatestEditTime = DateTime.Now;
            UtilityInsertOrReplace(connection, transaction, data1, tableName2);

            transaction.Commit();
            Services.Search.WindowsSearchService.InvalidateActions();

            // 事务提交后再刷新动作页时间戳，避免把无关的库写进同一事务
            var db3 = new ActionPageDatabase();
            db3.UpdateActionPageLastEditTime(tableName2, buttonID2 / 100);
            if (tableName1 != tableName2 || buttonID1 / 100 != buttonID2 / 100)
                db3.UpdateActionPageLastEditTime(tableName1, buttonID1 / 100);

            return true;
        }

        /// <summary>
        /// 在给定事务内写入动作数据，供交换等需要原子性的流程复用。
        /// </summary>
        private static int UtilityInsertOrReplace(SQLiteConnection connection, SQLiteTransaction transaction, ButtonData buttonData, string tableName, bool overwrite = true)
        {
            string quotedTable = QuoteIdentifier(tableName);
            string query = $@"INSERT OR {(overwrite ? "REPLACE" : "IGNORE")} INTO {quotedTable}
                (ButtonID, Title, Location, ImagePath, Data1, Data2, Data3, Description, CreateTime, LatestEditTime, ActionType, UsedTimes, ActionUid)
                VALUES
                (@ButtonID, @Title, @Location, @ImagePath, @Data1, @Data2, @Data3, @Description, @CreateTime, @LatestEditTime, @ActionType, @UsedTimes, @ActionUid)";
            using var command = new SQLiteCommand(query, connection, transaction);
            string uid = buttonData.ActionUid;
            if (string.IsNullOrWhiteSpace(uid))
            {
                using var existing = new SQLiteCommand($"SELECT ActionUid FROM {quotedTable} WHERE ButtonID = @id", connection, transaction);
                existing.Parameters.AddWithValue("@id", buttonData.ButtonID);
                uid = existing.ExecuteScalar() as string;
            }
            if (string.IsNullOrWhiteSpace(uid)) uid = Guid.NewGuid().ToString("N");
            buttonData.ActionUid = uid;
            command.Parameters.AddWithValue("@ActionUid", uid);
            command.Parameters.AddWithValue("@ButtonID", buttonData.ButtonID);
            command.Parameters.AddWithValue("@Title", buttonData.Title);
            command.Parameters.AddWithValue("@Location", buttonData.Location);
            command.Parameters.AddWithValue("@ImagePath", buttonData.ImagePath);
            command.Parameters.AddWithValue("@Data1", buttonData.Data1 ?? "");
            command.Parameters.AddWithValue("@Data2", buttonData.Data2 ?? "");
            command.Parameters.AddWithValue("@Data3", buttonData.Data3 ?? "");
            command.Parameters.AddWithValue("@Description", buttonData.Description);
            command.Parameters.AddWithValue("@CreateTime", buttonData.CreateTime);
            command.Parameters.AddWithValue("@LatestEditTime", buttonData.LatestEditTime);
            command.Parameters.AddWithValue("@ActionType", buttonData.ActionType);
            command.Parameters.AddWithValue("@UsedTimes", buttonData.UsedTimes);
            return command.ExecuteNonQuery();
        }

        /// <summary>
        /// 更新 ButtonID
        /// </summary>
        /// <param name="connection"> 数据库连接 </param>
        /// <param name="tableName"> 数据库表名 </param>
        /// <param name="oldButtonID"> 要更改的 ButtonID </param>
        /// <param name="newButtonID"> 目标 ButtonID </param>
        private void UpdateButtonID(SQLiteConnection connection, string tableName, int oldButtonID, int newButtonID)
        {
            string quotedTable = QuoteIdentifier(tableName);
            using var command = new SQLiteCommand($@"UPDATE {quotedTable} SET ButtonID = @NewButtonID WHERE ButtonID = @OldButtonID", connection);
            command.Parameters.AddWithValue("@NewButtonID", newButtonID);
            command.Parameters.AddWithValue("@OldButtonID", oldButtonID);
            command.ExecuteNonQuery();
        }

        /// <summary>
        /// 将按钮数据迁移到新表
        /// </summary>
        /// <param name="buttonID">按钮ID</param>
        /// <param name="sourceTable">源表名</param>
        /// <param name="targetTable">目标表名</param>
        private void MoveButtonDataToNewTable(SQLiteConnection connection, int buttonID, ButtonData buttonData, string sourceTable, string targetTable)
        {
            using var transaction = connection.BeginTransaction();
            string quotedTargetTable = QuoteIdentifier(targetTable);
            string query = $@"INSERT INTO {quotedTargetTable} 
                (ButtonID, Title, Location, ImagePath, Data1, Data2, Data3, Description, CreateTime, LatestEditTime, ActionType, UsedTimes, ActionUid)
                VALUES 
                (@ButtonID, @Title, @Location, @ImagePath, @Data1, @Data2, @Data3, @Description, @CreateTime, @LatestEditTime, @ActionType, @UsedTimes, @ActionUid)";
            using var command = new SQLiteCommand(query, connection);
            command.Parameters.AddWithValue("@ActionUid", string.IsNullOrWhiteSpace(buttonData.ActionUid) ? Guid.NewGuid().ToString("N") : buttonData.ActionUid);
            command.Parameters.AddWithValue("@ButtonID", buttonID);
            command.Parameters.AddWithValue("@Title", buttonData.Title);
            command.Parameters.AddWithValue("@Location", buttonData.Location);
            command.Parameters.AddWithValue("@ImagePath", buttonData.ImagePath);
            command.Parameters.AddWithValue("@Data1", buttonData.Data1);
            command.Parameters.AddWithValue("@Data2", buttonData.Data2);
            command.Parameters.AddWithValue("@Data3", buttonData.Data3);
            command.Parameters.AddWithValue("@Description", buttonData.Description);
            command.Parameters.AddWithValue("@CreateTime", buttonData.CreateTime);
            command.Parameters.AddWithValue("@LatestEditTime", buttonData.LatestEditTime);
            command.Parameters.AddWithValue("@ActionType", buttonData.ActionType);
            command.Parameters.AddWithValue("@UsedTimes", buttonData.UsedTimes);
            command.ExecuteNonQuery();
            transaction.Commit();
            Services.Search.WindowsSearchService.InvalidateActions();

            DeleteAction(buttonID, sourceTable);
        }

        /// <summary>
        /// 增加动作使用次数
        /// </summary>
        /// <param name="buttonID"> 要增加的动作ID </param>
        public void IncreaseActionUsedTimes(int buttonID, string tableName, string actionUid)
        {
            if (!Guid.TryParseExact(actionUid, "N", out _)) return;
            using var connection = OpenConnection();
            string quotedTable = QuoteIdentifier(tableName);
            // 异步计数期间槽位可能已被其他动作占用，必须同时核对动作身份。
            using var command = new SQLiteCommand($@"UPDATE {quotedTable} SET UsedTimes = UsedTimes + 1 WHERE ButtonID = @ButtonID AND ActionUid = @uid", connection);
            command.Parameters.AddWithValue("@ButtonID", buttonID);
            command.Parameters.AddWithValue("@uid", actionUid);
            command.ExecuteNonQuery();
        }

        /// <summary>
        /// 根据输入的字符串和数字 A，获取符合条件的 ButtonData
        /// </summary>
        /// <param name="tableName"> Button前缀 </param>
        /// <param name="a"> 数字 A </param>
        public List<ButtonData> GetPagesOfButtons(string tableName, int a)
        {
            List<ButtonData> buttonDatas = GetButtonDataByTableName(tableName); // 获取所有以 pfefix 开头的 ButtonData
            var matchedButtons = buttonDatas
                .Where(b => b.ButtonID / 100 == a)
                .ToList(); // 返回符合条件的 ButtonData 列表
            return matchedButtons; // 返回符合条件的 ButtonData 列表
        }

        /// <summary>
        /// 根据输入的字符串和数字 A1、A2，交换符合条件的 ButtonID 的 A 部分
        /// </summary>
        /// <param name="prefix"> Button的字符串索引 </param>
        /// <param name="a1"> A1 部分 </param>
        /// <param name="a2"> A2 部分 </param>
        public void SwapButtonAValues(string prefix, int a1, int a2)
        {
            var a1ButtonDatas = GetPagesOfButtons(prefix, a1); // 获取 A1 部分的 ButtonData
            var a2ButtonDatas = GetPagesOfButtons(prefix, a2); // 获取 A2 部分的 ButtonData
            if (a1ButtonDatas.Count == 0 && a2ButtonDatas.Count == 0) return; // 两个部分没有 ButtonData，直接返回

            using var connection = OpenConnection(); // 打开数据库连接
            using var transaction = connection.BeginTransaction(); // 开始事务
            foreach (var buttonData in a1ButtonDatas.ToList()) // 更新 A1 部分的 ButtonID 为临时标识符
            {
                int newButtonID = -buttonData.ButtonID; // 新 ButtonID
                UpdateButtonID(connection, prefix, buttonData.ButtonID, newButtonID); // 更新 ButtonID

                var index = a1ButtonDatas.IndexOf(buttonData); // 获取索引
                if (index != -1) a1ButtonDatas[index].ButtonID = newButtonID; // 更新字典中的 ButtonID
            }

            foreach (var buttonData in a2ButtonDatas.ToList()) // 更新 A2 部分的 ButtonID 为目标 ID
            {
                int bcPart = buttonData.ButtonID % 100; // 目标 ID 的 B 和 C 部分
                int newButtonID = a1 * 100 + bcPart; // 新 ButtonID
                UpdateButtonID(connection, prefix, buttonData.ButtonID, newButtonID); // 更新 ButtonID
            }

            foreach (var buttonData in a1ButtonDatas.ToList()) // 更新临时标识符的 ButtonID 为目标 ID
            {
                int bcPart = -buttonData.ButtonID % 100; // 目标 ID 的 B 和 C 部分
                int newButtonID = a2 * 100 + bcPart; // 新 ButtonID
                UpdateButtonID(connection, prefix, buttonData.ButtonID, newButtonID); // 更新 ButtonID
            }
            transaction.Commit(); // 提交事务
            Services.Search.WindowsSearchService.InvalidateActions();

            ActionPageDatabase db3 = new(); // 实例化 ActionPageDatabase
            db3.UpdateActionPageLastEditTime(prefix, a1); // 更新动作页面的最后编辑时间
            db3.UpdateActionPageLastEditTime(prefix, a2); // 更新动作页面的最后编辑时间
        }

        /// <summary>
        /// 获取总的页面数
        /// </summary>
        /// <param name="tableName"> 目标样式名称 </param>
        public int GetTotalAntionPageIndex(string tableName)
        {
            using var connection = OpenConnection();
            string quotedTable = QuoteIdentifier(tableName);
            using var command = new SQLiteCommand($"SELECT MAX(ButtonID) FROM {quotedTable}", connection);
            var result = command.ExecuteScalar();

            if (result == null || result == DBNull.Value) return 1;

            int maxId = Convert.ToInt32(result);
            return (maxId / 100) + 1;
        }

        /// <summary>
        /// 将JSON文件中的数据导入数据库
        /// </summary>
        /// <param name="tableName"> 要导入数据的表名 </param>
        /// <param name="jsonFilePath"> JSON文件的路径 </param>
        public void ImportJsonDataToList(string tableName, string jsonFilePath, int buttonID)
        {
            string json = File.ReadAllText(jsonFilePath); // 读取 JSON 文件
            ButtonData data = JsonSerializer.Deserialize<ButtonData>(json)
                ?? throw new InvalidDataException("动作文件内容为空。");
            ButtonData newData = new ButtonData
            {
                // 导入的动作始终是新的本地动作，即使替换了已占用的槽位。
                ActionUid = Guid.NewGuid().ToString("N"),
                ButtonID = buttonID,
                Title = data.Title,
                Location = data.Location,
                ImagePath = data.ImagePath,
                Data1 = data.Data1,
                Data2 = data.Data2,
                Data3 = data.Data3,
                Description = data.Description,
                CreateTime = data.CreateTime,
                LatestEditTime = DateTime.Now,
                ActionType = data.ActionType,
                UsedTimes = 0
            }; // 构造新的 ButtonData
            UpdateAction(newData, tableName); // 更新动作数据到数据库
        }

        /// <summary>
        /// 将动作数据导出为 JSON 文件，并在导出后在文件资源管理器中选中文件
        /// </summary>
        /// <param name="tableName">动作所在表名</param>
        /// <param name="buttonID">动作ID</param>
        /// <param name="outputPath">输出文件夹路径</param>
        public void ExportActionDataToJson(string tableName, int buttonID, string outputPath)
        {
            var data = GetButtonDataByID(buttonID, tableName); // 获取动作数据
            string fileName = $"{data.Title}_{DateTime.Now.ToString("yyyyMMdd_HHmmss")}.json"; // 构造文件名，日期与时间部分用下划线分隔
            string fullOutputPath = Path.Combine(outputPath, fileName); // 构造完整的输出路径
            string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }); // 序列化数据为 JSON 格式
            File.WriteAllText(fullOutputPath, json); // 写入 JSON 文件

            // 在文件资源管理器中选中文件
            string command = "/select, \"" + fullOutputPath + "\""; // 构造命令
            System.Diagnostics.Process.Start("explorer.exe", command); // 打开文件资源管理器并选中文件
        }

        /// <summary>
        /// 获取动作大小（字节）
        /// </summary>
        /// <param name="tableName"> 动作所在表名 </param>
        /// <param name="buttonID"> 动作ID </param>
        public int GetActionSize(string tableName, int buttonID)
        {
            var data = GetButtonDataByID(buttonID, tableName); // 获取动作数据
            if (data == null) return 0; // 增加判空保护
            return CalculateActionSizeInBytes(data);
        }

        /// <summary>
        /// 计算单个动作的估算字节大小
        /// </summary>
        /// <param name="data">动作数据</param>
        /// <returns>字节大小</returns>
        public static int CalculateActionSizeInBytes(ButtonData data)
        {
            if (data == null) return 0;

            int size = 0;
            size += data.Title?.Length * 2 ?? 0; // 标题字符串长度 * 2 (UTF-16)
            size += data.Location?.Length * 2 ?? 0; // 位置字符串长度 * 2
            size += data.ImagePath?.Length * 2 ?? 0; // 图片路径字符串长度 * 2
            size += data.Data1?.Length * 2 ?? 0; // 数据1字符串长度 * 2
            size += data.Data2?.Length * 2 ?? 0; // 数据2字符串长度 * 2
            size += data.Data3?.Length * 2 ?? 0; // 数据3字符串长度 * 2
            size += data.Description?.Length * 2 ?? 0; // 描述字符串长度 * 2

            // 固定大小计算
            size += 4; // ActionType（枚举）
            size += 4; // ButtonID（int）
            size += 8; // CreateTime（DateTime）
            size += 8; // LatestEditTime（DateTime）
            size += 4; // UsedTimes（int）

            return size;
        }

        /// <summary>
        /// 按标题关键词搜索动作，遍历所有表
        /// </summary>
        public List<(ButtonData Data, string TableName)> GetButtonsByTitle(string keyword)
            => GetButtonsByTitle(keyword, CancellationToken.None);

        internal List<(ButtonData Data, string TableName)> GetButtonsByTitle(
            string keyword, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var results = new List<(ButtonData Data, string TableName)>();
            if (string.IsNullOrWhiteSpace(keyword))
                return results;

            using var connection = OpenConnection();
            foreach (var tableName in GetAllTableNames(connection, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                string quotedTable = QuoteIdentifier(tableName);
                using var command = new SQLiteCommand(
                    $"SELECT * FROM {quotedTable} WHERE Title LIKE @Title", connection);
                command.Parameters.AddWithValue("@Title", $"%{keyword}%");

                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    results.Add((ButtonDataHelper.FromReader(reader), tableName));
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            return results.OrderBy(x =>
            {
                int score = Shortpad.Contracts.Mcp.McpSearchSession.MatchScore(x.Data.Title ?? "", keyword.Trim());
                return score < 0 ? int.MaxValue : score;
            }).ToList();
        }

        /// <summary>
        /// 检查表是否存在
        /// </summary>
        /// <param name="tableName"> 要检查的表名 </param>
        public bool TableExists(string tableName)
        {
            using var connection = OpenConnection(); // 打开数据库连接
            using var command = new SQLiteCommand("SELECT name FROM sqlite_master WHERE type='table' AND name = @TableName;",connection);
            command.Parameters.AddWithValue("@TableName", tableName); // 绑定参数
            using var reader = command.ExecuteReader(); // 执行查询语句
            return reader.Read(); // 返回是否存在
        }

        /// <summary>
        /// 一次性获取某一页的所有按钮数据（避免循环查库）
        /// </summary>
        public Dictionary<int, ButtonData> GetButtonDataByPage(string tableName, int pageIndex)
        {
            var result = new Dictionary<int, ButtonData>();
            using var connection = OpenConnection();

            // 表存在性检查和分页查询复用同一连接，避免每次预热/翻页多开一次数据库
            using (var existsCommand = new SQLiteCommand(
                "SELECT name FROM sqlite_master WHERE type='table' AND name = @TableName;", connection))
            {
                existsCommand.Parameters.AddWithValue("@TableName", tableName);
                using (var existsReader = existsCommand.ExecuteReader())
                {
                    if (!existsReader.Read()) return result;
                }
            }

            int minId = pageIndex * 100;
            int maxId = (pageIndex + 1) * 100;
            string quotedTable = QuoteIdentifier(tableName);

            using var command = new SQLiteCommand($"SELECT * FROM {quotedTable} WHERE ButtonID >= @MinId AND ButtonID < @MaxId", connection);
            command.Parameters.AddWithValue("@MinId", minId);
            command.Parameters.AddWithValue("@MaxId", maxId);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var data = ButtonDataHelper.FromReader(reader);
                result[data.ButtonID] = data;
            }
            return result;
        }

        /// <summary>
        /// 遍历所有表，将 ImagePath 中的旧根路径替换为新根路径。
        /// </summary>
        /// <param name="oldRoot">旧图片根路径（例如 C:\\Users\\LENOVO\\AppData\\Roaming\\Anonymity\\Shortpad）</param>
        /// <param name="newRoot">新图片根路径（例如 C:\\Downloads）</param>
        public void MigrateImagePathRoot(string oldRoot, string newRoot)
        {
            if (string.IsNullOrWhiteSpace(oldRoot) || string.IsNullOrWhiteSpace(newRoot))
            {
                return;
            }

            string normalizedOld = oldRoot.Trim();
            string normalizedNew = newRoot.Trim();
            if (string.Equals(normalizedOld, normalizedNew, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var tableNames = GetAllTableNames();
            if (tableNames == null || tableNames.Count == 0)
            {
                return;
            }

            using var connection = OpenConnection();
            using var transaction = connection.BeginTransaction();
            foreach (var table in tableNames)
            {
                if (table.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string quotedTable = QuoteIdentifier(table);
                string sql = $"UPDATE {quotedTable} " +
                             "SET ImagePath = REPLACE(COALESCE(ImagePath, ''), @OldRoot, @NewRoot) " +
                             "WHERE ImagePath LIKE @OldLike";

                using var cmd = new SQLiteCommand(sql, connection, transaction);
                cmd.Parameters.AddWithValue("@OldRoot", normalizedOld);
                cmd.Parameters.AddWithValue("@NewRoot", normalizedNew);
                cmd.Parameters.AddWithValue("@OldLike", normalizedOld + "%");

                cmd.ExecuteNonQuery();
            }
            transaction.Commit();
            Services.Search.WindowsSearchService.InvalidateActions();
        }

        /// <summary>
        /// 取出所有表中的全部动作，供上层做匹配
        /// </summary>
        public List<(ButtonData Data, string TableName)> GetAllButtons()
            => GetAllButtons(CancellationToken.None);

        internal List<(ButtonData Data, string TableName)> GetAllButtons(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var results = new List<(ButtonData Data, string TableName)>();
            using var connection = OpenConnection();
            var tables = GetAllTableNames(connection, cancellationToken);

            foreach (var tableName in tables)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string quotedTable = QuoteIdentifier(tableName);
                using var command = new SQLiteCommand($"SELECT * FROM {quotedTable}", connection);
                using var reader = command.ExecuteReader();

                while (reader.Read())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    results.Add((ButtonDataHelper.FromReader(reader), tableName));
                }
            }

            return results;
        }

    }
}
