using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Shortpad.Helpers.Common;

namespace Shortpad.Views.Settings;

public partial class LogControl : UserControl
{
    private IReadOnlyList<AppLogEntry> entries = [];
    private CancellationTokenSource? loading;
    private int unreadable;

    public LogControl() => InitializeComponent();

    private async void OnLoaded(object sender, RoutedEventArgs e) => await RefreshAsync();

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        loading?.Cancel();
        loading = null;
    }

    private async void RefreshClick(object sender, RoutedEventArgs e) => await RefreshAsync();

    private async Task RefreshAsync()
    {
        loading?.Cancel();
        using var source = new CancellationTokenSource();
        loading = source;
        Status.Text = "正在读取日志…";
        try
        {
            var result = await Task.Run(() => AppLogReader.Read(AppLog.CurrentFilePath, source.Token), source.Token);
            if (loading != source || source.IsCancellationRequested) return;
            entries = result.Entries;
            unreadable = result.UnreadableFiles;
            ApplyFilter();
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception) { if (loading == source) Status.Text = "读取日志失败，请检查日志目录权限。"; }
        finally { if (loading == source) loading = null; }
    }

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (IsInitialized && LogList != null && SearchBox != null && LevelBox != null) ApplyFilter();
    }

    private void ApplyFilter()
    {
        string? level = LevelBox.SelectedIndex switch { 1 => "INFO", 2 => "WARN", 3 => "ERROR", _ => null };
        string query = SearchBox.Text.Trim();
        var filtered = entries.Where(x => (level == null || x.Level == level) &&
            (query.Length == 0 || x.Message.Contains(query, StringComparison.OrdinalIgnoreCase) ||
             x.Timestamp.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        LogList.ItemsSource = filtered;
        LogList.SelectedIndex = filtered.Length == 0 ? -1 : 0;
        Status.Text = $"显示 {filtered.Length} / {entries.Count} 条最近记录（最多 1000 条）" +
            (unreadable == 0 ? "" : $"，{unreadable} 个文件无法读取");
    }

    private void LogSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailBox == null || CopyButton == null) return;
        var selected = LogList.SelectedItem as AppLogEntry;
        DetailBox.Text = selected == null ? "" : $"[{selected.Timestamp}] [{selected.Level}] {selected.Message}";
        CopyButton.IsEnabled = selected != null;
    }

    private void CopyClick(object sender, RoutedEventArgs e)
    {
        try { if (DetailBox.Text.Length > 0) Clipboard.SetText(DetailBox.Text); }
        catch (Exception) { Status.Text = "复制失败，请稍后重试。"; }
    }

    private void OpenFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppLog.DirectoryPath);
            Process.Start(new ProcessStartInfo(AppLog.DirectoryPath) { UseShellExecute = true });
        }
        catch (Exception) { Status.Text = "无法打开日志目录，请检查目录权限。"; }
    }
}
