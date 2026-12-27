using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using Shortpad.Helpers.UI;
using Shortpad.Services.Updates;
using Shortpad.Views.Settings;

namespace Shortpad.Windows.ToolWindows;

public partial class UpdateHistoryWindow : Window
{
    private readonly Uri? releasePage;

    public UpdateHistoryWindow()
    {
        InitializeComponent();
        AppThemeHelper.AttachWindow(this);
        var result = UpdateService.Current.Result;
        releasePage = result?.Newer == true ? result.Release?.Page : null;
        ReleaseStatus.Text = result?.Message ?? "以下为随 Shortpad 提供的版本记录。";
        ReleaseButton.Visibility = releasePage == null ? Visibility.Collapsed : Visibility.Visible;
        if (result?.Newer == true && !string.IsNullOrWhiteSpace(result.Release?.Notes))
        {
            ReleaseNotes.Text = result.Release.Notes;
            ReleaseNotes.Visibility = Visibility.Visible;
        }
        try
        {
            using var stream = Application.GetResourceStream(new Uri("VersionInfo.json", UriKind.Relative))?.Stream;
            if (stream != null) HistoryList.ItemsSource = JsonSerializer.Deserialize<VersionInfoRoot>(stream)?.Versions;
        }
        catch (JsonException) { ReleaseStatus.Text = "本地更新历史格式无效。"; }
    }

    private void OpenRelease(object sender, RoutedEventArgs e)
    {
        if (releasePage == null) return;
        try { Process.Start(new ProcessStartInfo(releasePage.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { ReleaseStatus.Text = "无法打开浏览器：" + ex.Message; }
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
