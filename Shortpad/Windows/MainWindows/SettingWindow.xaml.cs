using Shortpad.Views.Settings.Integration.Plugins;
using Shortpad.Views.Settings.Integration.Mcp;
using Shortpad.Database.SettingRepositories;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.Common;
using Shortpad.Contracts.Models;
using System.Windows.Threading;
using System.Windows.Controls;
using Shortpad.Views.Settings;
using System.Threading.Tasks;
using Shortpad.Database.Core;
using System.ComponentModel;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Media;
using Shortpad.Helpers.UI;
using System.Windows.Data;
using System.Diagnostics;
using System.Reflection;
using Shortpad.UI.Media;
using Shortpad.Managers;
using Microsoft.Win32;
using System.Windows;
using System.IO;

namespace Shortpad.Windows.MainWindows
{
    public partial class SettingWindow : Window
    {
        public readonly SettingManager _settingManager = new();

        public SettingWindow()
        {
            InitializeComponent();
            AppThemeHelper.AttachWindow(this);
            InitializeNavigation();
        }

        #region 窗口生命周期

        // 初始化窗口
        private async void SettingWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_initializing || _navigationReady) return;
            _initializing = true;
            try
            {
            await _settingManager.CacheOriginalSettingsAsync(); // 缓存原始设置
            if (_closed) return;
            var convention = SettingDatabase.GetAllConventions().FirstOrDefault();
            _rememberPage = convention?.RememberLastPage == true;
            Navigate(_rememberPage ? SettingsPageIds.FromStored(convention!.LastPage) : SettingsPageId.Convention,
                record: false);
            _navigationReady = true;

            CancelSettingsButton.Visibility = Visibility.Hidden; // 初始化时隐藏撤销按钮，因为还没有修改
            }
            finally { _initializing = false; }
        }

        protected override void OnClosed(EventArgs e)
        {
            _closed = true;
            base.OnClosed(e);
            TestButtonHoverState.IsHovered = false;
            PageHost.Content = null;
        }

        #endregion

        #region 设置保存与撤销

        private bool _savingSettings;

        private async Task RunSettingsOperationAsync(Func<Task> operation)
        {
            if (_savingSettings) return;
            _savingSettings = true;
            SettingsContent.IsEnabled = false;
            try { await operation(); }
            catch (Exception ex)
            {
                AppLog.Error("处理设置失败", ex);
                new ToastManager().Show("处理设置失败，请检查日志。", ToastType.Error);
            }
            finally
            {
                SettingsContent.IsEnabled = true;
                _savingSettings = false;
            }
        }

        // 撤销修改
        private async void CancelSettingsButton_Click(object sender, RoutedEventArgs e)
            => await RunSettingsOperationAsync(CancelSettingsAsync);

        private async Task CancelSettingsAsync()
        {
            var previousConventions = _settingManager.conventions;
            var previousPanel = _settingManager.openMainWindowConditions;
            var radialCheckpoint = _radial?.CreateCurrentCheckpoint();
            if (_radial is { CanUndo: true } && !_radial.UndoDraft(out var radialError))
            {
                ShowRadialError(radialError);
                return;
            }
            _settingManager.RestoreOriginalSettings(); // 恢复原始设置
            RefreshCurrentSettingsDisplay(); // 刷新当前显示的界面
            var result = await SaveSettingsAsync();
            if (!result.settingsWritten || !result.settingsLoadSuccess)
            {
                if (!result.settingsWritten)
                {
                    _settingManager.conventions = previousConventions;
                    _settingManager.openMainWindowConditions = previousPanel;
                    if (radialCheckpoint != null && !_radial!.RestoreSaveCheckpoint(radialCheckpoint, out var error))
                        ShowRadialError(error);
                    RefreshCurrentSettingsDisplay();
                }
                ShowSaveResultMessage(result);
                return;
            }
            SyncPageMemoryAfterSave();
            CancelSettingsButton.Visibility = result.autostartSuccess ? Visibility.Hidden : Visibility.Visible;
            AppStateManager.NotifyConventionsChanged(); // 恢复后同样要让主窗重新加载常规设置
            RefreshTrayIconForBothStates(); // 保存设置后刷新托盘图标
            if (!result.autostartSuccess) ShowSaveResultMessage(result);
        }

        // 应用设置
        private async void ApplySettings(object sender, RoutedEventArgs e)
            => await RunSettingsOperationAsync(ApplySettingsAsync);

        private async Task ApplySettingsAsync()
        {
            var radialCheckpoint = _radial?.CreateSaveCheckpoint();
            if (_radial != null && !_radial.ApplyDraft(out var radialError))
            {
                Navigate(SettingsPageId.Radial);
                ShowRadialError(radialError);
                return;
            }
            if (_settingManager.IsSettingsChanged() || _radial?.CanUndo == true) // 检查是否需要显示撤销按钮
            {
                CancelSettingsButton.Visibility = Visibility.Visible;
            }

            var result = await SaveSettingsAsync(); // 保存设置并获取结果
            if (!result.settingsWritten && radialCheckpoint != null &&
                !_radial!.RestoreSaveCheckpoint(radialCheckpoint, out var rollbackError))
                ShowRadialError(rollbackError);
            if (result.settingsWritten && result.settingsLoadSuccess)
            {
                SyncPageMemoryAfterSave();
                if (_currentPage == SettingsPageId.Convention) RefreshCurrentSettingsDisplay();
                AppStateManager.NotifyConventionsChanged();
                RefreshTrayIconForBothStates();
            }
            else if (!result.settingsWritten && _currentPage == SettingsPageId.Convention)
                RefreshCurrentSettingsDisplay();
            ShowSaveResultMessage(result); // 显示保存结果信息
        }

        /// <summary>
        /// 异步保存设置
        /// </summary>
        private sealed record SettingsSaveResult(bool autostartSuccess, string? autostartError,
            bool settingsLoadSuccess, bool settingsWritten, string? saveError = null);

        private async Task<SettingsSaveResult> SaveSettingsAsync()
        {
            return await Task.Run(() =>
            {
                bool autostartSuccess = true; // 开机自启动设置成功标志
                string? autostartError = null;

                Shortpad.Models.Settings.Convention? convention;
                try { convention = SettingDatabase.GetAllConventions().FirstOrDefault(); }
                catch (Exception ex)
                {
                    Debug.WriteLine("读取设置失败：" + ex);
                    return new SettingsSaveResult(true, null, false, false, "读取设置失败，未保存更改。");
                }
                bool originalAutoStart = convention?.AutoStart ?? false; // 保存原始的开机自启动设置
                bool newAutoStart = _settingManager.conventions?.AutoStart ?? false; // 新的开机自启动设置

                Action? rollbackAutoStart = null;
                if (originalAutoStart != newAutoStart || _settingManager.AutoStartRepairRequested)
                {
                    autostartSuccess = AutoStartHelper.TrySet(newAutoStart,
                        AutoStartHelper.GetExecutablePath(), out autostartError, out rollbackAutoStart);
                    if (!autostartSuccess && _settingManager.conventions != null)
                        _settingManager.conventions.AutoStart = originalAutoStart;
                }
                _settingManager.AutoStartRepairRequested = false;

                try
                {
                using var connection = SettingDatabase.OpenConnection();
                using var transaction = connection.BeginTransaction();
                if (_settingManager.conventions != null)
                {
                    ConventionRepository.ApplyConventionSettings(connection, transaction,
                        autostartSuccess
                            ? _settingManager.conventions.AutoStart
                            : originalAutoStart,
                        _settingManager.conventions.ShowNotification,
                        _settingManager.conventions.ShowAddImage,
                        _settingManager.conventions.HideTooltip,
                        _settingManager.conventions.LongPressThreshold,
                        _settingManager.conventions.MouseMovePixels,
                        _settingManager.conventions.LoopPageFlipping,
                        _settingManager.conventions.RememberLastPage,
                        _settingManager.conventions.EnableMemoryOptimization,
                        _settingManager.conventions.TrayIconPathRunning,
                        _settingManager.conventions.TrayIconPathPaused,
                        _settingManager.conventions.UseMenuAnimation,
                        convention?.IsDarkTheme ?? false
                    ); // 更新常规设置

                    // 标题单独更新：它不参与 ApplyConventionSettings 的参数列表
                    ConventionRepository.UpdatePanelTitle(connection, transaction, _settingManager.conventions.PanelTitle);
                }

                if (_settingManager.openMainWindowConditions != null)
                {
                    OpenMainWindowRepository.ApplyOpenMainWindowSettings(connection, transaction,
                        _settingManager.openMainWindowConditions.OpenMainWindowByMiddleMouseClick,
                        _settingManager.openMainWindowConditions.OpenMainWindowByX1MouseClick,
                        _settingManager.openMainWindowConditions.OpenMainWindowByX2MouseClick,
                        _settingManager.openMainWindowConditions.OpenMainWindowByCtrl_MiddleMouseClick,
                        _settingManager.openMainWindowConditions.OpenMainWindowByCtrl_RightMouseClick,
                        _settingManager.openMainWindowConditions.OpenMainWindowByMiddleMouseClickLonger,
                        _settingManager.openMainWindowConditions.OpenMainWindowByRightMouseClickLonger,
                        _settingManager.openMainWindowConditions.OpenMainWindowByRightMouseClick_Move,
                        _settingManager.openMainWindowConditions.OpenMainWindowByCtrl,
                        _settingManager.openMainWindowConditions.WindowStartupLocation
                    ); // 更新弹出面板设置
                }

                var blacklistSetting = AppStateManager.BlacklistSettings;
                if (blacklistSetting != null)
                {
                    BlacklistRepository.UpdateSetting(connection, transaction, blacklistSetting);
                } // 更新黑名单设置
                transaction.Commit();
                }
                catch (Exception ex)
                {
                    AppLog.Error("保存设置失败", ex);
                    if (rollbackAutoStart != null)
                    {
                        try
                        {
                            rollbackAutoStart();
                            ConventionRepository.UpdateAutoStart(originalAutoStart);
                        }
                        catch (Exception rollbackError)
                        {
                            AppLog.Error("恢复启动项失败", rollbackError);
                            if (_settingManager.conventions != null) _settingManager.conventions.AutoStart = originalAutoStart;
                            return new SettingsSaveResult(autostartSuccess, autostartError, false, false,
                                "保存失败，启动项回滚也失败，请检查启动应用设置。");
                        }
                    }
                    if (_settingManager.conventions != null) _settingManager.conventions.AutoStart = originalAutoStart;
                    return new SettingsSaveResult(autostartSuccess, autostartError, false, false,
                        "保存设置失败，启动项更改已尽可能恢复。");
                }

                bool settingsLoadSuccess = true; // 设置加载成功标志
                try
                {
                    AppStateManager.LoadSettings(); // 刷新弹出面板设置
                    if (Application.Current is App app) app.ReloadRadial();
                }
                catch (Exception ex)
                {
                    AppLog.Error("重新加载设置失败", ex);
                    settingsLoadSuccess = false; // 设置加载失败
                }

                return new SettingsSaveResult(autostartSuccess, autostartError, settingsLoadSuccess, true);
            });
        }

        /// <summary>
        /// 显示保存结果消息
        /// </summary>
        private void ShowSaveResultMessage(SettingsSaveResult result)
        {
            string message;
            if (!result.settingsWritten)
                message = result.saveError ?? "保存设置失败！";
            else if (!result.autostartSuccess)
            {
                message = string.IsNullOrWhiteSpace(result.autostartError)
                    ? "设置开机自启动失败！"
                    : $"设置开机自启动失败：{result.autostartError}";
            }
            else if (!result.settingsLoadSuccess)
            {
                message = "设置应用失败！";
            }
            else
            {
                message = "已保存设置！";
            }

            var toast = new ToastManager(); // 消息提醒管理器
            toast.Show(message, ToastType.Common); // 弹出消息提醒
        }

        /// <summary>
        /// 刷新两种状态下的托盘图标（运行/暂停）
        /// </summary>
        public void RefreshTrayIconForBothStates()
        {
            var conventions = _settingManager.conventions;
            Shortpad.Managers.AppStateManager.NotifyTrayIconChanged(
                conventions.TrayIconPathRunning,
                conventions.TrayIconPathPaused
            );
        }

        #endregion

        #region 设置页面导航

        private sealed record PageEntry(SettingsPageId Id, string Group, string Title,
            string Keywords, ImageSource Icon, Func<UserControl> Create, bool ShowFooter = true, bool Hidden = false);

        private List<PageEntry> _pages = new();
        private ListCollectionView? _pageView;
        private SettingsPageId? _currentPage;
        private bool _navigationReady;
        private bool _initializing;
        private bool _closed;
        private bool _navigating;
        private bool _filtering;
        private bool _rememberPage;
        private RadialSettingsControl? _radial;
        private int? _savedRadialTrigger;

        internal int ReservedRadialTrigger
        {
            get
            {
                if (_radial?.ReservedTrigger is int draft) return draft;
                if (_savedRadialTrigger is int saved) return saved;
                var config = Shortpad.Services.Radial.RadialConfigurationStore.ForCurrentUser().Load().Configuration;
                return (_savedRadialTrigger = config.Enabled ? config.TriggerKey : 0).Value;
            }
        }

        internal void RefreshRadialTriggerChoices() =>
            _radial?.RefreshTriggerAvailability(_settingManager.openMainWindowConditions);

        private RadialSettingsControl GetRadialPage()
        {
            if (_radial != null) return _radial;
            _radial = new RadialSettingsControl();
            _radial.DraftChanged += () =>
            {
                if (_radial.CanUndo) CancelSettingsButton.Visibility = Visibility.Visible;
            };
            _radial.SectionSelected += NotifyRadialSection;
            return _radial;
        }

        private static void ShowRadialError(string? error) =>
            new ToastManager().Show(error ?? "轮盘设置失败。", ToastType.Common);

        private void InitializeNavigation()
        {
            _pages = new()
            {
                new(SettingsPageId.Convention, "基础设置", "常规", "启动 面板 托盘 更新", LucideIcons.Settings, () => new ConventionControl(this)),
                new(SettingsPageId.PanelTriggers, "基础设置", "面板触发", "弹出面板 鼠标 键盘 快捷键", LucideIcons.Panels, () => new OpenMainWindowControl(this)),
                new(SettingsPageId.Radial, "基础设置", "轮盘菜单", "八方向 触发 动作 场景", LucideIcons.Radar, GetRadialPage),
                new(SettingsPageId.FunctionShortcuts, "基础设置", "功能快捷键", "全局 快捷键", LucideIcons.Keyboard, () => new FunctionShortcutKeysControl(this), Hidden: true),
                new(SettingsPageId.Blacklist, "基础设置", "黑名单", "禁用 应用 全屏 白名单", LucideIcons.Ban, () => new BlacklistControl(this)),
                new(SettingsPageId.Appearance, "基础设置", "外观", "主题 颜色 字体 背景 圆角", LucideIcons.Palette, () => new AppearanceControl(this)),
                new(SettingsPageId.Mcp, "插件与集成", "MCP", "AI Codex Claude Cursor 连接 权限", LucideIcons.Link, () => new McpControl(), false),
                new(SettingsPageId.Plugins, "插件与集成", "插件管理", "插件 工具 扩展", LucideIcons.Puzzle, () => new PluginManagementControl()),
                new(SettingsPageId.Logs, "关于", "日志", "运行 诊断 错误 警告 记录", LucideIcons.ScrollText, () => new LogControl(), false),
                new(SettingsPageId.About, "关于", "关于 Shortpad", "版本 隐私 许可 备份 数据", LucideIcons.Info, () => new AboutShortpadControl(this), false)
            };
            _pageView = new ListCollectionView(_pages);
            _pageView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(PageEntry.Group)));
            _pageView.Filter = item => item is PageEntry page &&
                (!page.Hidden || !string.IsNullOrWhiteSpace(SearchBox.Text)) && MatchesSearch(page, SearchBox.Text);
            NavigationList.ItemsSource = _pageView;
        }

        private static bool MatchesSearch(PageEntry page, string? query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            string text = page.Title + " " + page.Group + " " + page.Keywords;
            return query.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
        }

        private static SettingsPageId ParentPage(SettingsPageId id) => id switch
        {
            SettingsPageId.Privacy => SettingsPageId.About,
            SettingsPageId.RadialActions => SettingsPageId.Radial,
            _ => id
        };

        private void Navigate(SettingsPageId id, bool record = true, bool force = false)
        {
            PageEntry? page = _pages.FirstOrDefault(p => p.Id == ParentPage(id));
            if (page == null)
            {
                id = SettingsPageId.Convention;
                page = _pages[0];
            }
            if (_currentPage == id && !force) return;

            _navigating = true;
            try
            {
                // 构造下一页之前释放上一页。
                PageHost.Content = null;
                var content = page.Create();
                PageHost.Content = content;
                _currentPage = id;
                if (content is RadialSettingsControl radial)
                {
                    radial.RefreshTriggerAvailability(_settingManager.openMainWindowConditions);
                    radial.SelectSection(id == SettingsPageId.RadialActions);
                }
                NavigationList.SelectedItem = _pageView?.Contains(page) == true ? page : null;
                SettingsFooter.Visibility = page.ShowFooter ? Visibility.Visible : Visibility.Collapsed;
                if (id == SettingsPageId.Privacy && content is AboutShortpadControl about)
                    about.Privacy_StatementButton_Click(null, null);
                if (record && _navigationReady && !string.IsNullOrWhiteSpace(SearchBox.Text))
                    SearchBox.Clear();
            }
            finally { _navigating = false; }
            if (record && _navigationReady) RecordCurrentPage();
        }

        // 关于页面有两个子标签。将真实的标签切换记录为导航。
        internal void NotifyAboutSection(bool privacy)
        {
            if (_navigating || _currentPage is not (SettingsPageId.About or SettingsPageId.Privacy)) return;
            var id = privacy ? SettingsPageId.Privacy : SettingsPageId.About;
            if (_currentPage == id) return;
            _currentPage = id;
            if (_navigationReady) RecordCurrentPage();
        }

        private void NotifyRadialSection(bool actions)
        {
            if (_navigating || _currentPage is not (SettingsPageId.Radial or SettingsPageId.RadialActions)) return;
            var id = actions ? SettingsPageId.RadialActions : SettingsPageId.Radial;
            if (_currentPage == id) return;
            _currentPage = id;
            if (_navigationReady) RecordCurrentPage();
        }

        private void RecordCurrentPage()
        {
            if (!_rememberPage || _currentPage is not { } id) return;
            try { ConventionRepository.RecordLastPage((int)id); }
            catch (Exception ex) { AppLog.Error("保存设置页面失败", ex); }
        }

        private void SyncPageMemoryAfterSave()
        {
            _rememberPage = _settingManager.conventions?.RememberLastPage == true;
            if (_rememberPage) RecordCurrentPage();
        }

        private void RefreshCurrentSettingsDisplay()
        {
            if (_currentPage is { } id) Navigate(id, record: false, force: true);
        }

        private void NavigationList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_navigationReady || _navigating || _filtering) return;
            if (NavigationList.SelectedItem is not PageEntry page) return;
            Navigate(page.Id);
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_pageView == null) return;
            _filtering = true;
            try
            {
                _pageView.Refresh();
                // 过滤仅预览结果，绝不打开或记录页面。
                NavigationList.SelectedItem = _pages.FirstOrDefault(p =>
                    p.Id == (_currentPage is { } current ? ParentPage(current) : (SettingsPageId?)null)
                    && MatchesSearch(p, SearchBox.Text));
            }
            finally { _filtering = false; }
        }

        private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SearchBox.Clear();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && _pageView != null && !string.IsNullOrWhiteSpace(SearchBox.Text))
            {
                if (_pageView.Cast<PageEntry>().FirstOrDefault() is { } page)
                {
                    Navigate(page.Id);
                    SearchBox.Clear();
                    NavigationList.Focus();
                }
                e.Handled = true;
            }
        }

        #endregion
    }
}
