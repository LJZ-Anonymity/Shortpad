using Shortpad.Models.Settings;
using Shortpad.Database.Core;
using System.Data.SQLite;

namespace Shortpad.Database.SettingRepositories
{
    /// <summary>
    /// Convention 表数据访问：常规设置、LastPage、TotalUsageTime
    /// </summary>
    public static class ConventionRepository
    {
        /// <summary>面板窗口标题的默认值</summary>
        public const string DefaultPanelTitle = "Shortpad";

        /// <summary>
        /// 打开数据库连接
        /// </summary>
        public static SQLiteConnection OpenConnection() => DatabaseHelper.OpenConnection("Setting.db");

        /// <summary>
        /// 建表并插入默认数据（仅在数据库文件首次创建时调用）
        /// </summary>
        public static void EnsureInitialized()
        {
            using var connection = OpenConnection(); // 打开数据库连接
            using var createConventionCommand = new SQLiteCommand(SQLStatements.CreateConventionTable, connection); // 创建 SQLiteCommand 对象
            createConventionCommand.ExecuteNonQuery(); // 执行创建表的命令

            // 只在没有数据时插入默认行。该方法可能被重复调用（例如数据目录被清空后重建），
            // 无条件插入会产生重复行，导致后续 FirstOrDefault 取到的不是预期那条。
            if (!HasAnyConvention(connection))
                InsertDefaultConventionData(); // 插入默认数据
        }

        /// <summary>Convention 表是否已有数据</summary>
        private static bool HasAnyConvention(SQLiteConnection connection)
        {
            using var command = new SQLiteCommand("SELECT COUNT(1) FROM Convention;", connection);
            return Convert.ToInt64(command.ExecuteScalar()) > 0;
        }

        // 插入默认数据
        private static void InsertDefaultConventionData()
        {
            using var connection = OpenConnection(); // 打开数据库连接
            var defaults = (false, true, true, 0.0, false, 300, 50, true, false, 111, true, "pack://application:,,,/Resources/Images/States/app_enabled.png", "pack://application:,,,/Resources/Images/States/app_disabled.png", true, false, DefaultPanelTitle); // 使用参数元组封装默认值
            var parameters = new Dictionary<string, object>
            {
                ["@AutoStart"] = defaults.Item1,
                ["@ShowNotification"] = defaults.Item2,
                ["@ShowAddImage"] = defaults.Item3,
                ["@TotalUsageTime"] = defaults.Item4,
                ["@HideTooltip"] = defaults.Item5,
                ["@LongPressThreshold"] = defaults.Item6,
                ["@MouseMovePixels"] = defaults.Item7,
                ["@LoopPageFlipping"] = defaults.Item8,
                ["@RememberLastPage"] = defaults.Item9,
                ["@LastPage"] = defaults.Item10,
                ["@EnableMemoryOptimization"] = defaults.Item11,
                ["@TrayIconPathRunning"] = defaults.Item12,
                ["@TrayIconPathPaused"] = defaults.Item13,
                ["@UseMenuAnimation"] = defaults.Item14,
                ["@IsDarkTheme"] = defaults.Item15,
                ["@PanelTitle"] = defaults.Item16
            }; // 使用字典批量绑定参数
            using var command = new SQLiteCommand(SQLStatements.InsertConvention, connection); // 创建 SQLiteCommand 对象
            foreach (var param in parameters)
                command.Parameters.AddWithValue(param.Key, param.Value); // 绑定参数
            command.ExecuteNonQuery(); // 执行插入命令
        }

        /// <summary>
        /// 更新Convention设置信息
        /// </summary>
        public static void ApplyConventionSettings(bool autostart, bool shownotification, bool showaddimage, bool hideTooltip, int longPressThreshold, int mouseMovePixels, bool loopPageFlipping, bool rememberLastPage, bool enableMemoryOptimization, string trayIconPathRunning, string trayIconPathPaused, bool useMenuAnimation, bool isDarkTheme)
        {
            using var connection = SettingDatabase.OpenConnection();
            using var transaction = connection.BeginTransaction();
            ApplyConventionSettings(connection, transaction, autostart, shownotification, showaddimage, hideTooltip, longPressThreshold, mouseMovePixels, loopPageFlipping, rememberLastPage, enableMemoryOptimization, trayIconPathRunning, trayIconPathPaused, useMenuAnimation, isDarkTheme);
            transaction.Commit();
        }

        internal static void ApplyConventionSettings(SQLiteConnection connection, SQLiteTransaction transaction, bool autostart, bool shownotification, bool showaddimage, bool hideTooltip, int longPressThreshold, int mouseMovePixels, bool loopPageFlipping, bool rememberLastPage, bool enableMemoryOptimization, string trayIconPathRunning, string trayIconPathPaused, bool useMenuAnimation, bool isDarkTheme)
        {
            using var command = new SQLiteCommand(SQLStatements.UpdateConvention, connection, transaction); // 创建 SQLiteCommand 对象
            command.Parameters.AddWithValue("@AutoStart", autostart); // 是否开机自启
            command.Parameters.AddWithValue("@ShowNotification", shownotification); // 是否显示通知
            command.Parameters.AddWithValue("@ShowAddImage", showaddimage); // 是否显示添加图片
            command.Parameters.AddWithValue("@HideTooltip", hideTooltip); // 是否隐藏提示
            command.Parameters.AddWithValue("@LongPressThreshold", longPressThreshold); // 长按阈值
            command.Parameters.AddWithValue("@MouseMovePixels", mouseMovePixels); // 鼠标移动像素
            command.Parameters.AddWithValue("@LoopPageFlipping", loopPageFlipping); // 是否循环翻页
            command.Parameters.AddWithValue("@RememberLastPage", rememberLastPage); // 是否记住设置窗口中最后打开的页面
            command.Parameters.AddWithValue("@EnableMemoryOptimization", enableMemoryOptimization); // 是否启用内存优化
            command.Parameters.AddWithValue("@TrayIconPathRunning", trayIconPathRunning); // 运行时托盘图标路径
            command.Parameters.AddWithValue("@TrayIconPathPaused", trayIconPathPaused); // 暂停时托盘图标路径
            command.Parameters.AddWithValue("@UseMenuAnimation", useMenuAnimation); // 是否启用菜单动画
            command.Parameters.AddWithValue("@IsDarkTheme", isDarkTheme); // 是否启用暗黑主题
            command.ExecuteNonQuery(); // 执行更新命令

        }

        /// <summary>
        /// 更新面板窗口标题
        /// </summary>
        public static void UpdatePanelTitle(string panelTitle)
        {
            using var connection = SettingDatabase.OpenConnection();
            using var transaction = connection.BeginTransaction();
            UpdatePanelTitle(connection, transaction, panelTitle);
            transaction.Commit();
        }

        internal static void UpdatePanelTitle(SQLiteConnection connection, SQLiteTransaction transaction, string panelTitle)
        {
            using var command = new SQLiteCommand(SQLStatements.UpdatePanelTitle, connection, transaction); // 创建 SQLiteCommand 对象
            // 空标题回退到默认值，避免标题栏出现空白
            command.Parameters.AddWithValue("@PanelTitle",
                string.IsNullOrWhiteSpace(panelTitle) ? DefaultPanelTitle : panelTitle.Trim());
            command.ExecuteNonQuery(); // 执行更新命令

        }

        /// <summary>
        /// 设置窗口中最后打开的页面
        /// </summary>
        public static void RecordLastPage(int lastPage)
        {
            using var connection = OpenConnection(); // 打开数据库连接
            using var command = new SQLiteCommand(SQLStatements.UpdateLastPage, connection); // 创建 SQLiteCommand 对象
            command.Parameters.AddWithValue("@LastPage", lastPage); // 绑定参数
            command.ExecuteNonQuery(); // 执行更新命令
        }

        /// <summary>
        /// 保存总使用时长
        /// </summary>
        public static void SaveTotalUsageTime(double totalUsageTime)
        {
            using var connection = OpenConnection(); // 打开数据库连接
            using var transaction = connection.BeginTransaction(); // 开启事务
            using var command = new SQLiteCommand(SQLStatements.UpdateTotalUsageTime, connection); // 创建 SQLiteCommand 对象
            command.Parameters.AddWithValue("@TotalUsageTime", totalUsageTime); // 设置参数
            command.ExecuteNonQuery(); // 执行更新命令
            transaction.Commit(); // 提交事务
        }

        internal static void AddTotalUsageTime(double seconds)
        {
            using var connection = OpenConnection();
            AddTotalUsageTime(connection, seconds);
        }

        internal static void AddTotalUsageTime(SQLiteConnection connection, double seconds)
        {
            if (!double.IsFinite(seconds) || seconds <= 0) return;
            using var command = new SQLiteCommand(
                "UPDATE Convention SET TotalUsageTime = COALESCE(TotalUsageTime, 0) + @seconds WHERE ID = 1", connection);
            command.Parameters.AddWithValue("@seconds", seconds);
            if (command.ExecuteNonQuery() != 1)
                throw new InvalidOperationException("使用时长记录不存在。");
        }

        /// <summary>
        /// 获取常规设置信息
        /// </summary>
        /// <returns> Convention 类 </returns>
        public static List<Convention> GetAllConventions()
        {
            var conventions = new List<Convention>(); // 创建一个空的 Convention 列表
            using var connection = OpenConnection(); // 打开数据库连接
            using var transaction = connection.BeginTransaction(System.Data.IsolationLevel.ReadCommitted); // 开启事务
            using var command = new SQLiteCommand(SQLStatements.GetAllConventions, connection); // 创建 SQLiteCommand 对象
            using var reader = command.ExecuteReader(); // 执行查询并获取结果
            while (reader.Read())
            {
                conventions.Add(new Convention
                {
                    ID = reader.GetInt32(0), // 主键
                    AutoStart = reader.GetBoolean(1), // 是否开机自启
                    ShowNotification = reader.GetBoolean(2), // 是否显示通知
                    ShowAddImage = reader.GetBoolean(3), // 是否显示添加图片
                    TotalUsageTime = reader.GetDouble(4), // 总使用时长
                    HideTooltip = reader.GetBoolean(5), // 是否隐藏提示
                    LongPressThreshold = reader.GetInt32(6), // 长按阈值
                    MouseMovePixels = reader.GetInt32(7), // 鼠标移动像素
                    LoopPageFlipping = reader.GetBoolean(8), // 是否循环翻页
                    RememberLastPage = reader.GetBoolean(9), // 是否记住设置窗口中最后打开的页面
                    LastPage = reader.GetInt32(10), // 设置窗口中最后打开的页面
                    EnableMemoryOptimization = reader.GetBoolean(11), // 是否启用内存优化
                    TrayIconPathRunning = reader.GetString(12), // 运行时托盘图标路径
                    TrayIconPathPaused = reader.GetString(13), // 暂停时托盘图标路径
                    UseMenuAnimation = reader.GetBoolean(14), // 是否启用菜单动画
                    IsDarkTheme = reader.GetBoolean(15),
                    // 老库迁移后该列可能为 NULL，回退到默认标题
                    PanelTitle = reader.IsDBNull(16) || string.IsNullOrWhiteSpace(reader.GetString(16))
                        ? DefaultPanelTitle
                        : reader.GetString(16)
                }); // 将读取到的数据添加到列表中
            }
            transaction.Commit(); // 提交事务
            return conventions; // 返回所有 Convention 数据
        }

        /// <summary>
        /// 更新开机自启动状态
        /// </summary>
        public static void UpdateAutoStart(bool autoStart)
        {
            using var connection = OpenConnection(); // 打开数据库连接
            using var transaction = connection.BeginTransaction(); // 开启事务
            using var command = new SQLiteCommand(SQLStatements.UpdateAutoStart, connection); // 创建 SQLiteCommand 对象
            command.Parameters.AddWithValue("@AutoStart", autoStart); // 绑定参数
            command.ExecuteNonQuery(); // 执行更新命令
            transaction.Commit(); // 提交事务
        }

        // SQL 语句
        private static class SQLStatements
        {
            public const string CreateConventionTable = @"
            CREATE TABLE IF NOT EXISTS Convention
            (
                ID INTEGER PRIMARY KEY AUTOINCREMENT,
                AutoStart BOOLEAN,
                ShowNotification BOOLEAN,
                ShowAddImage BOOLEAN,
                TotalUsageTime REAL,
                HideTooltip BOOLEAN,
                LongPressThreshold INTEGER,
                MouseMovePixels INTEGER,
                LoopPageFlipping BOOLEAN,
                RememberLastPage BOOLEAN,
                LastPage INTEGER,
                EnableMemoryOptimization BOOLEAN,
                TrayIconPathRunning TEXT,
                TrayIconPathPaused TEXT,
                UseMenuAnimation BOOLEAN,
                IsDarkTheme BOOLEAN,
                PanelTitle TEXT
            );";
            public const string InsertConvention = @"
            INSERT INTO Convention
            (
                AutoStart,
                ShowNotification,   ShowAddImage,
                TotalUsageTime,     HideTooltip,
                LongPressThreshold, MouseMovePixels,
                LoopPageFlipping,   RememberLastPage,
                LastPage,           EnableMemoryOptimization,
                TrayIconPathRunning, TrayIconPathPaused,
                UseMenuAnimation,   IsDarkTheme, PanelTitle
            )
            VALUES
            (
                @AutoStart,
                @ShowNotification,  @ShowAddImage,
                @TotalUsageTime,    @HideTooltip,
                @LongPressThreshold,@MouseMovePixels,
                @LoopPageFlipping,  @RememberLastPage,
                @LastPage,          @EnableMemoryOptimization,
                @TrayIconPathRunning, @TrayIconPathPaused,
                @UseMenuAnimation,   @IsDarkTheme, @PanelTitle
            );";
            public const string UpdateConvention = @"
            UPDATE Convention SET
                AutoStart = @AutoStart,
                ShowNotification = @ShowNotification,
                ShowAddImage = @ShowAddImage,
                HideTooltip = @HideTooltip,
                LongPressThreshold = @LongPressThreshold,
                MouseMovePixels = @MouseMovePixels,
                LoopPageFlipping = @LoopPageFlipping,
                RememberLastPage = @RememberLastPage,
                EnableMemoryOptimization = @EnableMemoryOptimization,
                TrayIconPathRunning = @TrayIconPathRunning,
                TrayIconPathPaused = @TrayIconPathPaused,
                UseMenuAnimation = @UseMenuAnimation,
                IsDarkTheme = @IsDarkTheme
            WHERE ID = 1;";
            public const string GetAllConventions = "SELECT * FROM Convention;";
            public const string UpdateTotalUsageTime = @"
            UPDATE Convention SET
                TotalUsageTime = @TotalUsageTime
            WHERE ID = 1;"; // 更新使用总时长
            public const string UpdateLastPage = @"
            UPDATE Convention SET
                LastPage = @LastPage
            WHERE ID = 1;";
            public const string UpdatePanelTitle = @"
            UPDATE Convention SET
                PanelTitle = @PanelTitle
            WHERE ID = 1;";
            public const string UpdateAutoStart = @"
            UPDATE Convention SET
                AutoStart = @AutoStart
            WHERE ID = 1;";
        }
    }
}
