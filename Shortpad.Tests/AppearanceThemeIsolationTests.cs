using Shortpad.Database.SettingRepositories;
using Shortpad.Database.Core;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.UI;
using Shortpad.Managers;
using Shortpad.Models.Settings;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 主题隔离的集成回归。
/// 曾经的 BUG：暗色主题下修改亮色主题的字体，暗色界面的字体跟着变。
/// 这里从两个造成该现象的点同时锁住：
/// 1) 全局字体资源只允许在编辑当前生效主题时改动；
/// 2) 设置缓存必须跟随当前主题重新加载，否则改动会写到另一个主题的行。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public sealed class AppearanceThemeIsolationTests : IDisposable
{
    private readonly ITestOutputHelper _output;

    public AppearanceThemeIsolationTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// 编辑非当前主题时，全局字体门槛必须拒绝。
    /// 这正是暗色下改亮色字体却污染暗色界面的直接原因。
    /// </summary>
    [Theory]
    [InlineData(true)]  // 当前暗色，编辑亮色
    [InlineData(false)] // 当前亮色，编辑暗色
    public void EditingOtherTheme_DoesNotTouchGlobalFont(bool isDarkMode)
    {
        string active = isDarkMode ? "Dark" : "Light";
        string editing = isDarkMode ? "Light" : "Dark";

        Assert.True(AppThemeHelper.IsActiveTheme(active, isDarkMode), "当前主题应被判定为生效主题");
        Assert.False(AppThemeHelper.IsActiveTheme(editing, isDarkMode), "非当前主题不得改动全局字体");
    }

    /// <summary>
    /// 反复打开设置窗口时必须按当前主题重新加载。
    /// 旧实现首次加载后直接 return，缓存会一直停在第一次的主题上，
    /// 之后的修改就写进了错误的主题行，主窗自然不跟随。
    /// </summary>
    [Fact]
    public async Task LoadAppearance_ReloadsForCurrentTheme_EachTime()
    {
        EnsureDatabaseReady();

        var manager = new SettingManager();

        SetConventionDarkTheme(false); // 当前为亮色
        await manager.LoadAppearanceAsync();
        Assert.Equal("Light", manager.appearanceConditions.ThemeName);

        SetConventionDarkTheme(true); // 用户切到暗色
        await manager.LoadAppearanceAsync();

        _output.WriteLine($"theme={manager.appearanceConditions.ThemeName}");
        Assert.Equal("Dark", manager.appearanceConditions.ThemeName);
    }

    /// <summary>
    /// 同一集合里有用例会清空数据根目录，而 SettingDatabase 的静态构造只在首次访问时跑一次，
    /// 之后不会自动重建表。仓储的 EnsureInitialized 现在已幂等，可直接用来自愈。
    /// 重建后还需刷新 AppStateManager 的缓存，否则它仍持有旧库读出的状态。
    /// </summary>
    private static void EnsureDatabaseReady()
    {
        Directory.CreateDirectory(AppPathHelper.DatabaseFolder);
        ConventionRepository.EnsureInitialized();
        OpenMainWindowRepository.EnsureInitialized();
        AppearanceRepository.EnsureInitialized();
        BlacklistRepository.EnsureBlacklistInitialized();
        McpSettingsRepository.EnsureInitialized();
        AppStateManager.LoadSettings(); // 让静态缓存与当前库一致
    }

    /// <summary>修改 Convention.IsDarkTheme，模拟用户切换主题</summary>
    private static void SetConventionDarkTheme(bool isDark)
    {
        using var connection = ConventionRepository.OpenConnection();
        // 不假定自增 ID 一定是 1：共享库可能被其他用例重建过。
        using var command = new System.Data.SQLite.SQLiteCommand(
            "UPDATE Convention SET IsDarkTheme = @v;", connection);
        command.Parameters.AddWithValue("@v", isDark ? 1 : 0);
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        // 本类改了共享库里的主题标记，恢复成亮色，避免影响后续用例
        try { SetConventionDarkTheme(false); } catch { }
    }
}
