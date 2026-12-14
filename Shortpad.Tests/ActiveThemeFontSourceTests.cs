using Shortpad.Database.SettingRepositories;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.UI;
using Shortpad.Managers;
using System.Data.SQLite;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 菜单切换主题后，全局字体必须换成新主题自己的那一套。
/// 曾经的 BUG：切换只改了内存的 IsDarkMode，而字体刷新走的是
/// 「按数据库 IsDarkTheme 自动选择」的读取入口。数据库标记不随切换更新，
/// 于是刷新时又读回旧主题的字体，表现为主题切了、字体没变。
/// 这里锁住「按内存主题点名读取」这个前提：两套主题的字体确实不同。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public sealed class ActiveThemeFontSourceTests : IDisposable
{
    private readonly ITestOutputHelper _output;

    public ActiveThemeFontSourceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void ReadingByActiveThemeName_ReturnsEachThemesOwnFont()
    {
        EnsureDatabaseReady();
        WriteTheme("Light", font1: "宋体");
        WriteTheme("Dark", font1: "黑体");

        // 内存里切到亮色
        string light = AppThemeHelper.GetActiveThemeName(isDarkMode: false);
        var lightAppearance = AppearanceRepository.GetAppearanceSettingsByTheme(light).FirstOrDefault();
        Assert.NotNull(lightAppearance);
        Assert.Equal("宋体", lightAppearance!.Font1);

        // 内存里切到暗色
        string dark = AppThemeHelper.GetActiveThemeName(isDarkMode: true);
        var darkAppearance = AppearanceRepository.GetAppearanceSettingsByTheme(dark).FirstOrDefault();
        Assert.NotNull(darkAppearance);
        Assert.Equal("黑体", darkAppearance!.Font1);

        _output.WriteLine($"light={lightAppearance.Font1} dark={darkAppearance.Font1}");
    }

    [Fact]
    public void DatabaseFlag_DoesNotDriveActiveTheme()
    {
        EnsureDatabaseReady();
        WriteTheme("Light", font1: "宋体");
        WriteTheme("Dark", font1: "黑体");

        // 把数据库标记设成亮色，但内存主题是暗色。
        // 这正是菜单切换后的真实状态：数据库还没更新。
        SetConventionDarkTheme(false);

        var byDatabaseFlag = AppearanceRepository.GetAppearanceSettings().FirstOrDefault();
        var byMemoryTheme = AppearanceRepository
            .GetAppearanceSettingsByTheme(AppThemeHelper.GetActiveThemeName(isDarkMode: true))
            .FirstOrDefault();

        // 按数据库标记会拿到亮色字体（旧主题），这正是 BUG 的来源
        Assert.Equal("宋体", byDatabaseFlag!.Font1);
        // 只有按内存主题读取才是正确的暗色字体
        Assert.Equal("黑体", byMemoryTheme!.Font1);
        _output.WriteLine($"dbFlag={byDatabaseFlag.Font1} memory={byMemoryTheme.Font1}");
    }

    private static void EnsureDatabaseReady()
    {
        Directory.CreateDirectory(AppPathHelper.DatabaseFolder);
        ConventionRepository.EnsureInitialized();
        OpenMainWindowRepository.EnsureInitialized();
        AppearanceRepository.EnsureInitialized();
        BlacklistRepository.EnsureBlacklistInitialized();
        McpSettingsRepository.EnsureInitialized();
        AppStateManager.LoadSettings();
    }

    private static void SetConventionDarkTheme(bool isDark)
    {
        using var connection = ConventionRepository.OpenConnection();
        using var command = new SQLiteCommand("UPDATE Convention SET IsDarkTheme = @v;", connection);
        command.Parameters.AddWithValue("@v", isDark ? 1 : 0);
        command.ExecuteNonQuery();
    }

    private static void WriteTheme(string theme, string font1)
    {
        using var connection = AppearanceRepository.OpenConnection();
        using var delete = new SQLiteCommand("DELETE FROM Appearance WHERE ThemeName = @t;", connection);
        delete.Parameters.AddWithValue("@t", theme);
        delete.ExecuteNonQuery();

        using var insert = new SQLiteCommand(
            "INSERT INTO Appearance " +
            "(ThemeName, ButtonSize, ButtonGap, BorderWidth, ButtonCornerRadius, BackgroundColor, " +
            " BorderColor, ToolbarColor, ToolbarIconColor, ActionButtonColor, ActionButtonMouseOverColor, " +
            " BlankButtonColor, BlankButtonMouseOverColor, ButtonTextColor, Font1, Font2, FontSize, " +
            " FontWeight, BackgroundImagePath, BackgroundImageOpacity, Blur, Win11CornerRadius, " +
            " AutoHideTitleBar, ShowActionButtonMouseOver, HideActionNameAfterIcon, ShowActionIconShadow, " +
            " EnablePreview) " +
            "VALUES (@t, 72, 0.2, 1, 5, '#FFFFFFFF', '#FF000000', '#FFFFFFFF', '#FF000000', " +
            " '#FFEEEEEE', '#FFDDDDDD', '#FFFFFFFF', '#FFEEEEEE', '#FF000000', @f1, @f1, 12, 1, " +
            " '', 1, 0, 0, 0, 1, 0, 1, 0);", connection);
        insert.Parameters.AddWithValue("@t", theme);
        insert.Parameters.AddWithValue("@f1", font1);
        insert.ExecuteNonQuery();
    }

    public void Dispose()
    {
        // 恢复成默认状态，避免影响同一集合内的后续用例
        try { SetConventionDarkTheme(true); } catch { }
    }
}
