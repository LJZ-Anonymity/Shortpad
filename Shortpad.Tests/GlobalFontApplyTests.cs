using Shortpad.Database.Core;
using Shortpad.Database.SettingRepositories;
using Shortpad.Helpers.Platform;
using Shortpad.Managers;
using System.Data.SQLite;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 菜单切换主题后，全局字体资源的端到端验证。
/// 直接调用 App.ApplyGlobalFontFromDatabase（internal），检查 Application.Resources
/// 里的 GlobalFontFamily 是否换成了新主题那一套。
/// </summary>
[Collection(WpfCollection.Name)]
public sealed class GlobalFontApplyTests
{
    private readonly ITestOutputHelper _output;

    public GlobalFontApplyTests(ITestOutputHelper output) => _output = output;

    private static void RunSta(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (captured != null) throw new InvalidOperationException("STA 线程失败", captured);
    }

    private static void EnsureApplication()
    {
        if (Application.Current != null) return;

        // 测试进程内的 Application 是共享的：其他 WPF 用例看到 Application.Current 非空
        // 就会跳过自己的资源初始化，因此这里必须加载与 App.xaml 一致的样式字典，
        // 否则那些用例的窗口 XAML 解析会失败。
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        string[] dictionaries =
        {
            "BaseStyles.xaml",
            "CustomContextMenuStyle.xaml",
            "ComboBox/ComboBoxStyle.xaml",
            "ToggleButton/ToggleButton.xaml",
            "TextBlock/TextBlockStyles.xaml",
            "ScrollBar/ScrollBarStyle.xaml",
            "PasswordBox/PasswordBox.xaml",
            "ListView/ListViewStyles.xaml",
            "CheckBox/CheckBoxStyle.xaml",
            "GroupBox/GroupBoxStyle.xaml",
            "TextBox/TextBoxStyles.xaml",
            "ToolTip/TooltipStyle.xaml",
            "Canvas/CanvasStyles.xaml",
            "Button/ButtonStyles.xaml",
            "Slider/SliderStyle.xaml",
            "Image/ImageStyles.xaml"
        };
        foreach (string relative in dictionaries)
        {
            app.Resources.MergedDictionaries.Add(
                (ResourceDictionary)Application.LoadComponent(
                    new Uri($"/Shortpad.UI;component/Styles/{relative}", UriKind.Relative)));
        }
        app.Resources["GlobalFontFamily"] = new FontFamily("微软雅黑");
    }

    [Fact]
    public void ApplyingFont_FollowsInMemoryTheme_NotDatabaseFlag()
    {
        RunSta(() =>
        {
            EnsureApplication();
            EnsureDatabaseReady();

            WriteTheme("Light", font1: "Arial");
            WriteTheme("Dark", font1: "SimHei");

            // 数据库标记停在亮色，模拟「菜单刚切到暗色、还没同步数据库」的状态
            SetConventionDarkTheme(false);

            // 内存主题为暗色，字体应取暗色那一套
            AppStateManager.IsDarkMode = true;
            try
            {
                Shortpad.App.ApplyGlobalFontFromDatabase();

                var darkFont = Application.Current!.Resources["GlobalFontFamily"] as FontFamily;
                Assert.NotNull(darkFont);
                _output.WriteLine($"dark -> {darkFont!.Source}");
                Assert.Contains("SimHei", darkFont.Source);

                // 内存主题切到亮色，字体应换成亮色那一套
                AppStateManager.IsDarkMode = false;
                Shortpad.App.ApplyGlobalFontFromDatabase();

                var lightFont = Application.Current.Resources["GlobalFontFamily"] as FontFamily;
                Assert.NotNull(lightFont);
                _output.WriteLine($"light -> {lightFont!.Source}");
                Assert.Contains("Arial", lightFont.Source);
            }
            finally
            {
                // IsDarkMode 是全局状态，改动会影响同一进程内其他用例，测完复原
                AppStateManager.IsDarkMode = true;
            }
        });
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
}
