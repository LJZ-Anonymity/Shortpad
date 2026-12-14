using Shortpad.Database.SettingRepositories;
using Shortpad.Database.Upgrade.Versions;
using System.Data.SQLite;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// Convention.PanelTitle 的迁移与读写测试。
/// 已有数据库不会重跑建表语句，新增列必须靠 ALTER TABLE 补齐，
/// 这里验证老库升级后能读到默认标题，且写回可生效。
/// </summary>
public sealed class PanelTitleMigrationTests
{
    private readonly ITestOutputHelper _output;

    public PanelTitleMigrationTests(ITestOutputHelper output) => _output = output;

    /// <summary>构造一个不含 PanelTitle 的“老库”Convention 表</summary>
    private static void CreateLegacyTable(SQLiteConnection connection)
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
            VALUES (0,1,1,0,0,300,50,1,0,111,1,'run.png','pause.png',1,0);", connection);
        insert.ExecuteNonQuery();
    }

    [Fact]
    public void Upgrade_AddsColumnAndFillsDefault()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        CreateLegacyTable(connection);

        // 升级前没有该列，读取会报错
        Assert.False(ColumnExists(connection, "PanelTitle"));

        new UpgradeSchema_2_to_3().Upgrade(connection, null!);

        Assert.True(ColumnExists(connection, "PanelTitle"));

        using var read = new SQLiteCommand("SELECT PanelTitle FROM Convention WHERE ID = 1;", connection);
        var value = read.ExecuteScalar() as string;

        _output.WriteLine($"PanelTitle={value}");
        Assert.Equal(ConventionRepository.DefaultPanelTitle, value);
    }

    [Fact]
    public void Upgrade_IsIdempotent()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        CreateLegacyTable(connection);

        // 重复执行不应因列已存在而抛错
        var step = new UpgradeSchema_2_to_3();
        step.Upgrade(connection, null!);
        step.Upgrade(connection, null!);

        Assert.True(ColumnExists(connection, "PanelTitle"));
    }

    [Fact]
    public void Upgrade_PreservesExistingRows()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        CreateLegacyTable(connection);

        new UpgradeSchema_2_to_3().Upgrade(connection, null!);

        // 补列不能影响原有数据
        using var read = new SQLiteCommand("SELECT LongPressThreshold, LastPage FROM Convention WHERE ID = 1;", connection);
        using var reader = read.ExecuteReader();
        Assert.True(reader.Read());
        Assert.Equal(300, reader.GetInt32(0));
        Assert.Equal(111, reader.GetInt32(1));
    }

    [Fact]
    public void Upgrade_KeepsCustomTitleOnRerun()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        CreateLegacyTable(connection);

        var step = new UpgradeSchema_2_to_3();
        step.Upgrade(connection, null!);

        using (var update = new SQLiteCommand("UPDATE Convention SET PanelTitle = '自定义' WHERE ID = 1;", connection))
            update.ExecuteNonQuery();

        // 再次执行不能把用户设置的标题覆盖回默认值
        step.Upgrade(connection, null!);

        using var read = new SQLiteCommand("SELECT PanelTitle FROM Convention WHERE ID = 1;", connection);
        Assert.Equal("自定义", read.ExecuteScalar());
    }

    private static bool ColumnExists(SQLiteConnection connection, string column)
    {
        using var command = new SQLiteCommand("PRAGMA table_info(Convention);", connection);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
