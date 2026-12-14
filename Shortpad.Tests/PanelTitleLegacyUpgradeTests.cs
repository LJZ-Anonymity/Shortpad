using Shortpad.Database.SettingRepositories;
using Shortpad.Database.Upgrade.Versions;
using System.Data.SQLite;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 老库升级到含 PanelTitle 的完整验证。
/// 用真实的建表语句构造“升级前”的库，再执行迁移，
/// 确认旧数据保留、新列可读、标题可改。
/// </summary>
public sealed class PanelTitleLegacyUpgradeTests
{
    private readonly ITestOutputHelper _output;

    public PanelTitleLegacyUpgradeTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// 按版本 2 的结构建库：列与真实建表语句一致，只是没有 PanelTitle。
    /// 手写列顺序一旦与仓储的 SELECT * 不一致，读取就会错位，因此这里逐列对齐。
    /// </summary>
    private static void CreateV2Database(SQLiteConnection connection)
    {
        using var create = new SQLiteCommand(@"
            CREATE TABLE Convention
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
                IsDarkTheme BOOLEAN
            );", connection);
        create.ExecuteNonQuery();

        using var insert = new SQLiteCommand(@"
            INSERT INTO Convention
            (AutoStart, ShowNotification, ShowAddImage, TotalUsageTime, HideTooltip,
             LongPressThreshold, MouseMovePixels, LoopPageFlipping, RememberLastPage,
             LastPage, EnableMemoryOptimization, TrayIconPathRunning, TrayIconPathPaused,
             UseMenuAnimation, IsDarkTheme)
            VALUES (0, 1, 1, 12.5, 0, 300, 50, 1, 0, 111, 1, 'run.png', 'pause.png', 1, 0);", connection);
        insert.ExecuteNonQuery();
    }

    [Fact]
    public void LegacyDatabase_AfterUpgrade_ReadsDefaultTitleAndKeepsData()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        CreateV2Database(connection);

        new UpgradeSchema_2_to_3().Upgrade(connection, null!);

        // 按仓储的 SELECT * 顺序读取，确认补列后不会让既有列错位
        using var command = new SQLiteCommand("SELECT * FROM Convention;", connection);
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());

        Assert.Equal(0L, Convert.ToInt64(reader.GetValue(1)));   // AutoStart
        Assert.Equal(1L, Convert.ToInt64(reader.GetValue(2)));   // ShowNotification
        Assert.Equal(12.5, reader.GetDouble(4), 3);              // TotalUsageTime
        Assert.Equal(300L, Convert.ToInt64(reader.GetValue(6))); // LongPressThreshold
        Assert.Equal(111L, Convert.ToInt64(reader.GetValue(10)));// LastPage
        Assert.Equal("run.png", reader.GetString(12));           // TrayIconPathRunning

        // 新列在最后，且已填入默认标题
        string title = reader.GetString(16);
        _output.WriteLine($"title={title}");
        Assert.Equal(ConventionRepository.DefaultPanelTitle, title);
    }

    [Fact]
    public void LegacyDatabase_UpgradeThenChangeTitle_Succeeds()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        CreateV2Database(connection);

        new UpgradeSchema_2_to_3().Upgrade(connection, null!);

        // 升级后用户改标题，应能正常写入
        using var update = new SQLiteCommand(
            "UPDATE Convention SET PanelTitle = @t WHERE ID = 1;", connection);
        update.Parameters.AddWithValue("@t", "我的面板");
        update.ExecuteNonQuery();

        using var read = new SQLiteCommand("SELECT PanelTitle FROM Convention WHERE ID = 1;", connection);
        Assert.Equal("我的面板", read.ExecuteScalar() as string);
    }
}
