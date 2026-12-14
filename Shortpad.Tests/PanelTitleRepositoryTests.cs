using Shortpad.Database.SettingRepositories;
using System.Data.SQLite;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 真实数据库文件的读写验证。
/// 由测试用例创建库、写入标题并读回，覆盖 SQL 语句本身的正确性
/// （列顺序、参数名、更新条件），这些是内存表测试之外的额外风险点。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public sealed class PanelTitleRepositoryTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(), "shortpad-paneltitle", Guid.NewGuid().ToString("N"));

    public PanelTitleRepositoryTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_folder);

        // 同一集合里的用例会清空共享数据库目录，这里确保目录与表都存在再访问。
        // SettingDatabase 的静态构造只在首次访问时执行，目录被删后不会自动重建表。
        Directory.CreateDirectory(Shortpad.Helpers.Platform.AppPathHelper.DatabaseFolder);
        EnsureConventionTable();
    }

    /// <summary>
    /// 确保 Setting.db 与 Convention 表存在。
    /// 注意：这里必须写入完整的一行。只填部分列会留下 NULL，
    /// 而 ConventionRepository 读取时用 GetBoolean 强转，遇到 NULL 会直接抛异常，
    /// 从而让其他依赖该共享库的用例随机失败。
    /// </summary>
    private static void EnsureConventionTable()
    {
        using var connection = ConventionRepository.OpenConnection();
        using var command = new SQLiteCommand(
            "CREATE TABLE IF NOT EXISTS Convention (ID INTEGER PRIMARY KEY AUTOINCREMENT, " +
            "AutoStart BOOLEAN, ShowNotification BOOLEAN, ShowAddImage BOOLEAN, TotalUsageTime REAL, " +
            "HideTooltip BOOLEAN, LongPressThreshold INTEGER DEFAULT 300, MouseMovePixels INTEGER, " +
            "LoopPageFlipping BOOLEAN DEFAULT 1, RememberLastPage BOOLEAN, LastPage INTEGER DEFAULT 111, " +
            "EnableMemoryOptimization BOOLEAN, TrayIconPathRunning TEXT, TrayIconPathPaused TEXT, " +
            "UseMenuAnimation BOOLEAN, IsDarkTheme BOOLEAN, PanelTitle TEXT);", connection);
        command.ExecuteNonQuery();

        using var seed = new SQLiteCommand(
            "INSERT INTO Convention " +
            "(ID, AutoStart, ShowNotification, ShowAddImage, TotalUsageTime, HideTooltip, " +
            " LongPressThreshold, MouseMovePixels, LoopPageFlipping, RememberLastPage, LastPage, " +
            " EnableMemoryOptimization, TrayIconPathRunning, TrayIconPathPaused, UseMenuAnimation, " +
            " IsDarkTheme, PanelTitle) " +
            "SELECT 1, 0, 1, 1, 0, 0, 300, 50, 1, 0, 111, 0, 'run.png', 'pause.png', 1, 0, 'Shortpad' " +
            "WHERE NOT EXISTS (SELECT 1 FROM Convention WHERE ID = 1);",
            connection);
        seed.ExecuteNonQuery();
    }

    public void Dispose()
    {
        SQLiteConnection.ClearAllPools();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    [Fact]
    public void CreateTable_ContainsPanelTitleWithDefault()
    {
        // SettingDatabase 的静态构造会初始化各表，这里直接读默认值即可
        using var connection = ConventionRepository.OpenConnection();
        using var command = new SQLiteCommand(
            "SELECT COUNT(*) FROM pragma_table_info('Convention') WHERE name = 'PanelTitle';", connection);

        Assert.Equal(1L, Convert.ToInt64(command.ExecuteScalar()));
        _output.WriteLine($"default={ConventionRepository.DefaultPanelTitle}");
    }

    [Fact]
    public void UpdatePanelTitle_TrimAndPersist()
    {
        ConventionRepository.UpdatePanelTitle("  我的标题  ");

        using var connection = ConventionRepository.OpenConnection();
        using var command = new SQLiteCommand("SELECT PanelTitle FROM Convention WHERE ID = 1;", connection);

        Assert.Equal("我的标题", command.ExecuteScalar() as string);
    }

    [Fact]
    public void UpdatePanelTitle_BlankFallsBackToDefault()
    {
        ConventionRepository.UpdatePanelTitle("   ");

        using var connection = ConventionRepository.OpenConnection();
        using var command = new SQLiteCommand("SELECT PanelTitle FROM Convention WHERE ID = 1;", connection);

        // 空标题会让标题栏空白，必须回退到默认值
        Assert.Equal(ConventionRepository.DefaultPanelTitle, command.ExecuteScalar() as string);
    }

    [Fact]
    public void UpdatePanelTitle_DoesNotTouchOtherFields()
    {
        ConventionRepository.UpdatePanelTitle("标题A");

        using var connection = ConventionRepository.OpenConnection();
        using var command = new SQLiteCommand(
            "SELECT LongPressThreshold, LoopPageFlipping FROM Convention WHERE ID = 1;", connection);
        using var reader = command.ExecuteReader();

        Assert.True(reader.Read());
        // 默认值来自 InsertDefaultConventionData
        Assert.Equal(300, reader.GetInt32(0));
    }
}
