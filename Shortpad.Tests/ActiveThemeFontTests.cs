using Shortpad.Helpers.UI;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 全局字体资源的写入门槛。
/// 曾经的 BUG：暗色主题下修改亮色主题字体，暗色界面字体跟着变。
/// 原因是字体被直接写进应用级资源，绕过了主题隔离。
/// 现在只有编辑当前生效主题时才允许改动全局资源，这里锁住该判定。
/// </summary>
public sealed class ActiveThemeFontTests
{
    [Theory]
    [InlineData("Dark", true, true)]   // 暗色下编辑暗色：允许
    [InlineData("Light", false, true)] // 亮色下编辑亮色：允许
    public void EditingActiveTheme_AllowsGlobalFontWrite(string editing, bool isDark, bool expected)
    {
        Assert.Equal(expected, AppThemeHelper.IsActiveTheme(editing, isDark));
    }

    [Theory]
    [InlineData("Light", true)]  // 暗色主题下编辑亮色：必须拦截
    [InlineData("Dark", false)]  // 亮色主题下编辑暗色：必须拦截
    public void EditingInactiveTheme_BlocksGlobalFontWrite(string editing, bool isDark)
    {
        Assert.False(AppThemeHelper.IsActiveTheme(editing, isDark));
    }

    [Fact]
    public void MissingThemeName_BlocksGlobalFontWrite()
    {
        // 主题名缺失时无法确认是否当前主题，按最保守处理
        Assert.False(AppThemeHelper.IsActiveTheme(null, true));
        Assert.False(AppThemeHelper.IsActiveTheme(null, false));
        Assert.False(AppThemeHelper.IsActiveTheme("", true));
        Assert.False(AppThemeHelper.IsActiveTheme("   ", false));
    }

    [Fact]
    public void ThemeNameComparison_IgnoresCaseAndSurroundingSpaces()
    {
        Assert.True(AppThemeHelper.IsActiveTheme("dark", true));
        Assert.True(AppThemeHelper.IsActiveTheme("DARK", true));
        Assert.True(AppThemeHelper.IsActiveTheme(" light ", false));
    }

    [Theory]
    [InlineData(true, "Dark")]
    [InlineData(false, "Light")]
    public void ActiveThemeName_FollowsInMemoryFlag(bool isDarkMode, string expected)
    {
        // 主题只在内存中切换，数据库的 IsDarkTheme 不跟着变。
        // 按当前主题取字体必须走这里，否则菜单切主题后字体会停在原主题。
        Assert.Equal(expected, AppThemeHelper.GetActiveThemeName(isDarkMode));
    }

    [Theory]
    [InlineData(true, false)]  // 暗色主题：浅色标签不得选中
    [InlineData(false, true)]  // 亮色主题：浅色标签选中
    public void ThemeTab_SelectsTabMatchingActiveTheme(bool isDarkMode, bool lightSelected)
    {
        // XAML 里浅色标签默认 IsChecked=True，暗色主题下必须纠正，
        // 否则会出现「编辑暗色数据、标签却指向浅色」的错位。
        Assert.Equal(lightSelected, AppThemeHelper.IsLightTabSelected(isDarkMode));
    }
}
