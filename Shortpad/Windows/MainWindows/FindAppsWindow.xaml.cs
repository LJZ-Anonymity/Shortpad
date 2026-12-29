using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.UI;
using Shortpad.Managers.Platform;
using Shortpad.Models;
using Shortpad.Windows.ToolWindows;

namespace Shortpad.Windows.MainWindows;

/// <summary>应用选择窗口，可按名称/路径筛选、浏览可执行文件或从活动窗口拾取应用。</summary>
public partial class FindAppsWindow : Window
{
    private static WeakReference<FindAppsWindow> _findAppsWindowRef = new(null);
    public static FindAppsWindow? findAppsWindow
    {
        get => _findAppsWindowRef.TryGetTarget(out var window) ? window : null;
        set => _findAppsWindowRef = new(value);
    }
    public sealed class ApplicationSelectedEventArgs : EventArgs { public AppInfo SelectedApp { get; set; } = null!; }
    public event EventHandler<ApplicationSelectedEventArgs>? ApplicationSelected;
    public AppInfo? SelectedApp { get; private set; }
    private ICollectionView? view;
    private WindowSelectWindow? windowSelectWindow;
    private int loadVersion;

    public FindAppsWindow()
    {
        InitializeComponent();
        AppThemeHelper.AttachWindow(this);
        findAppsWindow = this;
    }

    private async void LoadApplications(object? sender, EventArgs e) => await ReloadAsync(false);

    private async Task ReloadAsync(bool refresh)
    {
        // 每次加载递增版本号，返回时若已有更新的加载请求则丢弃本次结果。
        int version = ++loadVersion;
        StatusText.Text = "正在加载…";
        try
        {
            var manager = new AppManager();
            if (refresh)
            {
                // 手动刷新时同时清除管理器缓存和全局搜索缓存，确保两边看到最新应用。
                manager.ClearCache();
                Shortpad.Services.Search.WindowsSearchService.InvalidateApplications();
            }
            var apps = await manager.LoadAllApplicationsAsync();
            if (version != loadVersion) return;
            view = CollectionViewSource.GetDefaultView(new ObservableCollection<AppInfo>(apps));
            ApplicationsListView.ItemsSource = view;
            ApplyFilter();
        }
        catch (Exception)
        {
            if (version == loadVersion) StatusText.Text = "应用列表加载失败，请刷新重试。";
        }
    }

    internal static bool Matches(AppInfo app, string query) =>
        string.IsNullOrWhiteSpace(query) ||
        (app.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
        (app.Location?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);

    private void ApplyFilter()
    {
        if (view == null) return;
        string query = SearchTextBox.Text.Trim();
        view.Filter = item => item is AppInfo app && Matches(app, query);
        StatusText.Text = view.Cast<object>().Count() + " 个应用";
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await ReloadAsync(true);
    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "程序或快捷方式|*.exe;*.lnk|所有文件|*.*", DereferenceLinks = false,
            Title = "选择应用程序"
        };
        if (dialog.ShowDialog(this) == true)
        {
            var app = new AppInfo { Name = Path.GetFileNameWithoutExtension(dialog.FileName), Location = dialog.FileName, Tag = dialog.FileName };
            if (ApplicationIconExtractor.Extract(dialog.FileName) is { } icon) app.Icon = icon;
            Complete(app);
        }
    }
    private void SelectWindowButton_Click(object sender, RoutedEventArgs e)
    {
        if (windowSelectWindow != null) return;
        windowSelectWindow = new WindowSelectWindow();
        windowSelectWindow.WindowSelected += OnWindowSelected;
        windowSelectWindow.SelectionEnded += (_, _) => windowSelectWindow = null;
        if (!windowSelectWindow.StartSelecting(this)) windowSelectWindow = null;
    }
    private void OnWindowSelected(object sender, WindowSelectWindow.WindowSelectedEventArgs e)
    {
        if (windowSelectWindow != null) windowSelectWindow.WindowSelected -= OnWindowSelected;
        windowSelectWindow = null;
        if (string.IsNullOrEmpty(e.ProcessPath) && e.WindowHandle == 0) return;
        string path = e.ProcessPath ?? "";
        var app = new AppInfo
        {
            // 无法取得进程路径的窗口以 hwnd: 句柄作为位置标识，名称使用窗口标题。
            Name = path.StartsWith("hwnd:", StringComparison.OrdinalIgnoreCase) ? e.WindowTitle : Path.GetFileNameWithoutExtension(path),
            Location = path, Tag = path
        };
        if (e.ProcessIcon != null) app.Icon = e.ProcessIcon;
        Complete(app);
    }
    private void ApplicationsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        SelectedApp = ApplicationsListView.SelectedItem as AppInfo;
        if (SaveButton != null) SaveButton.IsEnabled = SelectedApp != null;
    }
    private void SaveApplication(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ApplicationsListView.SelectedItem is AppInfo app) Complete(app);
    }
    private void SaveApp(object sender, RoutedEventArgs e)
    {
        if (ApplicationsListView.SelectedItem is AppInfo app) Complete(app);
    }
    private void Complete(AppInfo app)
    {
        SelectedApp = app;
        ApplicationSelected?.Invoke(this, new() { SelectedApp = app });
        Close();
    }
    private void CloseThisWindow(object sender, RoutedEventArgs e) => Close();
    private void WindowClosed(object? sender, EventArgs e)
    {
        // 使尚未完成的异步加载失效，并解除窗口选择事件避免回调到已关闭窗口。
        ++loadVersion;
        if (windowSelectWindow != null)
        {
            windowSelectWindow.WindowSelected -= OnWindowSelected;
            windowSelectWindow.Close();
            windowSelectWindow = null;
        }
        if (ReferenceEquals(findAppsWindow, this)) findAppsWindow = null;
        ApplicationSelected = null;
        view = null;
    }
}
