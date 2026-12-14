using Shortpad.Database.SettingRepositories;
using Shortpad.Helpers.Platform;
using Shortpad.Managers;
using System.Data.SQLite;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 设置窗口重开后必须读到库里最新的外观参数。
/// AppearanceThemeIsolationTests 锁住的是「主题切换后按新主题重载」，
/// 这里补一个互补的场景：同一主题下参数被别处改过（导入配置等），
/// 重开设置窗口也要显示最新值，而不是沿用旧缓存。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public sealed class AppearanceReloadTests : IDisposable
{
    private readonly ITestOutputHelper _output;

    public AppearanceReloadTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task LoadAppearanceAsync_PicksUpValuesChangedElsewhere()
    {
        EnsureDatabaseReady();
        SetConventionDarkTheme(true);
        WriteTheme("Dark", buttonSize: 60, buttonGap: 1);

        var manager = new SettingManager();
        await manager.LoadAppearanceAsync();
        Assert.Equal(60, manager.appearanceConditions.ButtonSize);

        // 模拟别处改了按钮尺寸（例如导入设置）
        WriteTheme("Dark", buttonSize: 75, buttonGap: 2);

        await manager.LoadAppearanceAsync();

        _output.WriteLine($"size={manager.appearanceConditions.ButtonSize} gap={manager.appearanceConditions.ButtonGap}");
        Assert.Equal(75, manager.appearanceConditions.ButtonSize);
        Assert.Equal(2, manager.appearanceConditions.ButtonGap);
    }

    /// <summary>共享库可能被其他用例清空，按幂等入口自愈后再同步静态缓存</summary>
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

    /// <summary>按完整列写入一行外观设置，缺失列会让 GetBoolean 强转抛异常</summary>
    private static void WriteTheme(string theme, double buttonSize, double buttonGap)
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
            "VALUES (@t, @size, @gap, 1, 5, '#FFFFFFFF', '#FF000000', '#FFFFFFFF', '#FF000000', " +
            " '#FFEEEEEE', '#FFDDDDDD', '#FFFFFFFF', '#FFEEEEEE', '#FF000000', '宋体', '宋体', 12, 1, " +
            " '', 1, 0, 0, 0, 1, 0, 1, 0);", connection);
        insert.Parameters.AddWithValue("@t", theme);
        insert.Parameters.AddWithValue("@size", buttonSize);
        insert.Parameters.AddWithValue("@gap", buttonGap);
        insert.ExecuteNonQuery();
    }

    public void Dispose()
    {
        // 本类改过主题标记与外观行，尽量恢复成不影响后续用例的状态
        try { SetConventionDarkTheme(false); } catch { }
    }
}
