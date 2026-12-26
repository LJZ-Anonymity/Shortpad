using Microsoft.Win32;
using Shortpad.Helpers.Common;
using Shortpad.Helpers.Platform;
using Shortpad.Managers;
using System.IO;
using System.Windows;

namespace Shortpad.Helpers.UI;

internal enum ThemePreferenceMode { Dark, Light, System }

internal static class ThemePreference
{
    private static string FilePath => Path.Combine(AppPathHelper.AppDataRoot, "theme-mode.txt");
    internal static ThemePreferenceMode Mode { get; private set; } = ThemePreferenceMode.Dark;

    // 单实例提示发生在数据库和 AppStateManager 初始化之前。
    internal static bool IsStartupDarkMode()
    {
        var mode = ThemePreferenceMode.Dark;
        try
        {
            if (File.Exists(FilePath) && Enum.TryParse<ThemePreferenceMode>(File.ReadAllText(FilePath).Trim(), out var saved) && Enum.IsDefined(saved))
                mode = saved;
        }
        catch (Exception ex) { AppLog.Error("读取启动主题模式失败", ex); }
        return mode == ThemePreferenceMode.Dark || mode == ThemePreferenceMode.System && !SystemUsesLightTheme();
    }

    internal static void Initialize()
    {
        try
        {
            if (File.Exists(FilePath) && Enum.TryParse<ThemePreferenceMode>(File.ReadAllText(FilePath).Trim(), out var mode) && Enum.IsDefined(mode))
                Mode = mode;
        }
        catch (Exception ex) { AppLog.Error("读取主题模式失败", ex); }
        Apply(refreshFont: false);
        try { SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged; }
        catch (Exception ex) { AppLog.Error("监听电脑主题失败", ex); }
    }

    internal static bool Select(ThemePreferenceMode mode)
    {
        try
        {
            string path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, mode.ToString());
            File.Move(temporary, path, true);
        }
        catch (Exception ex)
        {
            AppLog.Error("保存主题模式失败", ex);
            return false;
        }
        Mode = mode;
        Apply();
        return true;
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (Mode != ThemePreferenceMode.System) return;
        Application.Current?.Dispatcher.BeginInvoke(new Action(() => { if (Mode == ThemePreferenceMode.System) Apply(); }));
    }

    private static void Apply(bool refreshFont = true)
    {
        bool dark = Mode == ThemePreferenceMode.Dark || (Mode == ThemePreferenceMode.System && !SystemUsesLightTheme());
        if (AppStateManager.IsDarkMode == dark) return;
        AppStateManager.IsDarkMode = dark;
        if (refreshFont) App.RefreshGlobalFontForActiveTheme();
    }

    private static bool SystemUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is not int value || value != 0;
        }
        catch (Exception ex) { AppLog.Error("读取电脑主题失败", ex); return true; }
    }

    internal static void Dispose() => SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
}
