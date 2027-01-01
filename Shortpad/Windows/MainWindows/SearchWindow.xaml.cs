using Shortpad.Platform.Interaction;
using VisualTreeHelper = System.Windows.Media.VisualTreeHelper;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Shortpad.Contracts.Launching;
using Shortpad.Actions;
using Shortpad.Platform.Interaction;
using Shortpad.Managers.Platform;
using Shortpad.Contracts.Models;
using Shortpad.UI.UserControls;
using Shortpad.Services.Search;
using System.Windows.Controls;
using Shortpad.Helpers.Common;
using Shortpad.UI.Converters;
using Shortpad.UI.Media;
using System.Threading.Tasks;
using Shortpad.Database.Core;
using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Input;
using Shortpad.Helpers.UI;
using System.Diagnostics;
using Shortpad.Managers;
using Shortpad.Search;
using Shortpad.Models;
using System.Windows;

namespace Shortpad.Windows.MainWindows
{
    public partial class SearchWindow : Window
    {
        public bool IsPinned
        {
            get { return (bool)GetValue(IsPinnedProperty); }
            set { SetValue(IsPinnedProperty, value); }
        }

        public static readonly DependencyProperty IsPinnedProperty =
            DependencyProperty.Register("IsPinned", typeof(bool), typeof(SearchWindow),
                new PropertyMetadata(false));

        private const string PlaceholderText = "开始搜索(按F1查看说明)...";
        private const string PlaceholderTag = "Placeholder";
        private readonly Lazy<ActionManager> _actionManager = new(() => new ActionManager());
        private readonly Lazy<ButtonManager> _buttonManager = new(() => new ButtonManager());
        private ActionManager actionManager => _actionManager.Value;
        private ButtonManager buttonManager => _buttonManager.Value;
        private readonly Func<string, CancellationToken, List<(ButtonData Data, string TableName)>> _lookup;
        private readonly Func<ButtonData, string, Task>? _execute;
        private readonly Action<Button, string>? _contextMenu;
        private readonly Action<string>? _bingSearch;
        private readonly bool _activateOnLoad;
        private readonly WindowIdentity? _originalWindow;
        private readonly TextInputTarget? _pasteTarget;
        private bool _isLoaded = false;
        private bool _isClosing;
        private readonly CancellationTokenSource _windowIconCancellation = new();
        private readonly Dictionary<OpenWindowTarget, Task<ImageSource?>> _windowIcons = new();
        private readonly DebouncedQueryCoordinator<IReadOnlyList<SearchResult<WindowSearchTarget>>> _searchQueries = new();
        private readonly WindowsSearchService? _searchService;
        private readonly Func<ApplicationSearchTarget, Task>? _launchApplication;
        private bool _observingApplications;
        private readonly Dictionary<string, Button> _resultButtons = new();
        private readonly List<Button> _orderedResultButtons = new();
        private const int CollapsedResultCapacity = 5;
        private const double ResultRowHeight = 53;
        private const double ExpandedResultHeight = 8 * ResultRowHeight;
        private int _publishedResultCount;
        private bool _resultsHovered;
        private bool _helpHeld;
        private bool _loweredForWindowActivation;
        private TextComposition? _activeComposition;
        public Button targetButton;
        private long _contextRequest;
        public SearchWindow() : this(LookupActions, null, null, null, true)
        {
            _searchService = new WindowsSearchService();
            _pasteTarget = WindowInteractions.Current.CaptureTextTarget();
            _originalWindow = _pasteTarget?.Window ?? WindowInteractions.Current.CaptureWindow();
        }

        internal SearchWindow(
            Func<string, CancellationToken, List<(ButtonData Data, string TableName)>> lookup,
            Func<ButtonData, string, Task>? execute,
            Action<Button, string>? contextMenu,
            Action<string>? bingSearch,
            bool activateOnLoad, WindowsSearchService? searchService = null,
            Func<ApplicationSearchTarget, Task>? launchApplication = null)
        {
            _searchService = searchService;
            _launchApplication = launchApplication;
            _lookup = lookup;
            _execute = execute;
            _contextMenu = contextMenu;
            _bingSearch = bingSearch;
            _activateOnLoad = activateOnLoad;
            InitializeComponent();
            ScopePicker.ItemsSource = ScopedSearchQuery.Prefixes;
            Deactivated += (_, _) => HideHeldHelp();
            TextCompositionManager.AddPreviewTextInputStartHandler(SearchBox, CompositionStarted);
            TextCompositionManager.AddPreviewTextInputUpdateHandler(SearchBox, CompositionUpdated);
            TextCompositionManager.AddPreviewTextInputHandler(SearchBox, CompositionCompleted);
            SearchBox.LostKeyboardFocus += (_, _) => _activeComposition = null;
        }

        private static List<(ButtonData Data, string TableName)> LookupActions(string keyword, CancellationToken token)
        {
            var database = new ButtonDatabase();
            return database.GetButtonsByTitle(keyword, token);
        }

        private void SearchWindow_Loaded(object sender, RoutedEventArgs e)
        {
            IsPinned = AppStateManager.SearchWindowPinned;
            Topmost = IsPinned;

            const int DesignHeight = 380; // 设计器默认高度
            SizeToContent = SizeToContent.Manual;  // 仅临时锁定
            var workArea = SystemParameters.WorkArea; // 获取屏幕工作区
            Top = (workArea.Height - DesignHeight) / 2 + workArea.Top; // 计算窗口位置
            Dispatcher.BeginInvoke(new Action(() =>
            {
                SizeToContent = SizeToContent.Height; // 恢复动态布局能力
            }), System.Windows.Threading.DispatcherPriority.Render); // 刷新布局

            _isLoaded = true;
            if (_searchService != null)
                _ = WarmSearchAsync();
            if (_activateOnLoad) Activate();
        }

        // 更新按钮可见性
        private void UpdateButtonVisibility()
        {
            var buttons = new List<Button>
            {
                RunasCommandButton,
                OpenUrlCommandButton,
                SearchBingCommandButton,
                SearchBilibiliCommandButton,
                SearchGoogleCommandButton
            }; // 按钮列表

            bool isSearchBoxEmpty = string.IsNullOrWhiteSpace(SearchBox.Text) || SearchBox.Text == PlaceholderText ||
                ScopedSearchQuery.Parse(SearchBox.Text).Scope != SearchScope.Actions; // 是否搜索框为空
            buttons.ForEach(button => button.Visibility = isSearchBoxEmpty ? Visibility.Collapsed : Visibility.Visible); // 更新按钮可见性
        }

        // 当窗口失去焦点时关闭窗口。
        private void SearchWindow_Deactivated(object sender, EventArgs e)
        {
            if (!_isClosing && _isLoaded && !AppStateManager.SearchWindowPinned && !buttonManager.isClosing)
                Close();
        }

        // 当搜索框获得焦点时，如果内容为“开始搜索...”，则清空文本。
        private void SearchBox_GotFocus(object sender, RoutedEventArgs e)
        {
            var tb = (TextBox)sender;
            if (tb != null && tb.Text == PlaceholderText)
            {
                tb.Text = "";       // 清空文本
                tb.Tag = null;     // 退出占位符状态 → 自动用主题前景色
            }
        }

        // 当搜索框失去焦点时，如果内容为空，则恢复为初始提示文本和样式
        private void SearchBox_LostFocus(object sender, RoutedEventArgs e)
        {
            var tb = (TextBox)sender;
            if (tb != null && string.IsNullOrWhiteSpace(tb.Text))
            {
                tb.Text = PlaceholderText;   // 恢复占位文本
                tb.Tag = PlaceholderTag;    // 进入占位符状态 → 自动用占位符色
            }
        }

        // 搜索框内容发生变化时
        private async void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
            => await RefreshSearchAsync();

        private IReadOnlyList<SearchResult<WindowSearchTarget>> QueryResults(string keyword, CancellationToken token)
        {
            if (_searchService != null) return _searchService.Query(keyword, token);
            return _lookup(keyword, token).Select(x => new SearchResult<WindowSearchTarget>(
                x.TableName + ":" + x.Data.ButtonID, "actions", x.Data.Title, "Shortpad动作", 0,
                new(x.Data, x.TableName, null))).ToArray();
        }

        private static async Task WarmSearchAsync()
        {
            try { await WindowsSearchService.WarmActionsAsync(); }
            catch (Exception ex) { Debug.WriteLine($"Action index failed: {ex.GetType().Name}"); }
        }

        private async Task ObserveApplicationsAsync()
        {
            if (_observingApplications || _searchService?.UsesSystemApplications != true || WindowsSearchService.ApplicationsReady) return;
            _observingApplications = true;
            try
            {
                await WindowsSearchService.EnsureApplicationsAsync();
                if (_isLoaded && ScopedSearchQuery.Parse(SearchBox.Text).Scope == SearchScope.Applications)
                    await RefreshSearchAsync();
            }
            catch (Exception ex) { Debug.WriteLine($"Application index failed: {ex.GetType().Name}"); }
            finally { _observingApplications = false; }
        }

        private async Task RefreshSearchAsync()
        {
            if (!_isLoaded)
                return;

            UpdateButtonVisibility();
            string keyword = SearchBox.Text;
            var scope = ScopedSearchQuery.Parse(keyword);
            if (scope.Scope == SearchScope.Actions) UpdateSearchUrl();
            _publishedResultCount = 0;
            UpdateResultsScrollBar();
            ScrollViewer.ScrollToTop();
            foreach (var button in _resultButtons.Values)
                if (button.IsEnabled) button.IsEnabled = false;
            SearchHelp.Visibility = (_helpHeld || scope.Scope == SearchScope.Help) ? Visibility.Visible : Visibility.Collapsed;
            ScopePicker.Visibility = scope.Scope == SearchScope.ScopePicker ? Visibility.Visible : Visibility.Collapsed;
            if (ScopePicker.Visibility == Visibility.Visible && ScopePicker.SelectedIndex < 0) ScopePicker.SelectedIndex = 0;
            if (scope.Scope != SearchScope.Actions)
                SetWebButtonsVisible(false);
            if (string.IsNullOrWhiteSpace(keyword) || keyword == PlaceholderText || scope.Text.Length == 0)
            {
                _searchQueries.Cancel();
                ClearSearchResultButtons();
                return;
            }

            try
            {
                // SQLite 查询使用本地连接，结果仅在 UI 线程发布。
                await _searchQueries.RunAsync(keyword, QueryResults, results =>
                {
                    if (_isLoaded && SearchBox.Text == keyword)
                    {
                        AddResultButtons(results);
                        if (scope.Scope == SearchScope.Applications)
                            _ = ObserveApplicationsAsync();
                    }
                }, immediate: scope.Scope == SearchScope.Actions && _searchService?.HasWarmActions == true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"SearchWindow query failed: {ex.GetType().Name}");
            }
        }

        // 运行命令
        private void RunasCommandButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string command = (SearchBox.Text ?? string.Empty).Trim();
                if (command.Length == 0 || command == PlaceholderText)
                    return;
                var parts = SplitCommand(command); // 分割命令
                if (string.IsNullOrWhiteSpace(parts.fileName))
                {
                    actionManager.ShowToast("请输入要运行的命令！", ToastType.Warning);
                    return;
                }
                Process.Start(new ProcessStartInfo
                {
                    Arguments = parts.arguments,
                    FileName = parts.fileName,
                    UseShellExecute = true
                }); // 运行命令
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 2)
            {
                actionManager.ShowToast("找不到指定文件！", ToastType.Error);
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 193 || ex.NativeErrorCode == 1155)
            {
                actionManager.ShowToast("文件格式不支持直接执行！", ToastType.Error);
            }
            catch (ArgumentException)
            {
                actionManager.ShowToast("路径格式无效！", ToastType.Error);
            }
            catch
            {
                actionManager.ShowToast("运行失败！", ToastType.Error);
            }
        }

        /// <summary>
        /// 命令行分割辅助方法
        /// </summary>
        /// <param name="command"> 命令行 </param>
        private (string fileName, string arguments) SplitCommand(string command)
            => CommandLineHelper.SplitCommand(command);

        // 打开指定网址
        private void OpenUrlCommandButton_Click(object sender, RoutedEventArgs e)
        {
            actionManager.OpenUrl(OpenUrlCommandButton_Text.Text); // 默认浏览器打开网址
        }

        // 用必应搜索
        private void SearchBingCommandButton_Click(object sender, RoutedEventArgs e)
        {
            actionManager.OpenUrl(SearchBingCommandButton_Text.Text); //必应搜索
        }

        // 用百度搜索
        private void SearchBaiduCommandButton_Click(object sender, RoutedEventArgs e)
        {
            actionManager.OpenUrl(SearchBilibiliCommandButton_Text.Text); //百度搜索
        }

        // 用谷歌搜索
        private void SearchGoogleCommandButton_Click(object sender, RoutedEventArgs e)
        {
            actionManager.OpenUrl(SearchGoogleCommandButton_Text.Text); //谷歌搜索
        }

        // 更新搜索链接
        private void UpdateSearchUrl()
        {
            string normalizedUrl = SearchBox.Text == PlaceholderText
                ? string.Empty
                : NormalizeUrlFromInput(SearchBox.Text); // 规范化输入
            OpenUrlCommandButton_Text.Text = normalizedUrl;
            OpenUrlCommandButton_Title.Text = normalizedUrl;
            SearchBingCommandButton_Text.Text = $"https://cn.bing.com/search?q={Uri.EscapeDataString(SearchBox.Text ?? "")}";
            SearchGoogleCommandButton_Text.Text = $"https://www.google.com/search?q={Uri.EscapeDataString(SearchBox.Text ?? "")}";
            SearchBilibiliCommandButton_Text.Text = $"https://search.bilibili.com/all?keyword={Uri.EscapeDataString(SearchBox.Text ?? "")}";
        }

        /// <summary>
        /// 将用户输入规范化为用于“打开网址”的字符串。
        /// 规则：保留协议、路径、查询串、片段、端口与 IP 地址；
        /// 缺少协议时补 https://，单段主机名补 .com；其它自定义协议原样返回。
        /// </summary>
        private string NormalizeUrlFromInput(string input)
            => DomainHelper.NormalizeUrlFromInput(input);

        // 置顶切换
        private void PinToggle_Click(object sender, RoutedEventArgs e)
        {
            IsPinned = !IsPinned;
            AppStateManager.SearchWindowPinned = IsPinned;
            Topmost = IsPinned;
        }

        // 添加搜索结果按钮
        private void AddResultButtons(IReadOnlyList<SearchResult<WindowSearchTarget>> results)
        {
            _publishedResultCount = results.Count;
            string highlight = ScopedSearchQuery.Parse(SearchBox.Text).Text;
            var ids = results.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
            foreach (string id in _resultButtons.Keys.Where(id => !ids.Contains(id)).ToArray())
                RemoveResultButton(id);
            _orderedResultButtons.Clear();
            int position = 0;
            foreach (var result in results)
            {
                if (_resultButtons.TryGetValue(result.Id, out var existing) && Equals(existing.Tag, ResultTag(result.Value)))
                {
                    if (existing.Content is Grid grid && grid.Children.OfType<TextBlock>().FirstOrDefault() is { } title &&
                        title.GetValue(TextBlockHelper.HighlightProperty) is HighlightTextData previous &&
                        (previous.Keyword != highlight || previous.Text != result.Title))
                        TextBlockHelper.SetHighlight(title, new HighlightTextData { Text = result.Title, Keyword = highlight });
                    existing.IsEnabled = true;
                    // 多数更新保持原有顺序；避免为每一行做线性 IndexOf。
                    if (position >= stackPanel.Children.Count || !ReferenceEquals(stackPanel.Children[position], existing))
                    {
                        stackPanel.Children.Remove(existing);
                        stackPanel.Children.Insert(position, existing);
                    }
                    _orderedResultButtons.Add(existing);
                    position++;
                    continue;
                }
                if (existing != null)
                    RemoveResultButton(result.Id);
                var target = result.Value;
                var data = target.Action ?? new ButtonData { Title = result.Title };
                var btn = CreateSearchResultButton(data, result.Subtitle, target.Application?.Icon,
                    target.Application?.Icon == null ? target.Application?.Info : null, target.Action != null);
                if (target.Window is { } window)
                {
                    btn.Tag = window;
                    btn.MouseRightButtonDown -= Button_MouseRightButtonDown;
                }
                else if (target.Application is { } app)
                {
                    btn.Tag = app;
                    btn.MouseRightButtonDown -= Button_MouseRightButtonDown;
                }
                else
                {
                    btn.Name = $"{target.Table}{data.ButtonID}";
                    btn.Tag = new Tuple<string, ButtonData>(target.Table!, data);
                }
                _resultButtons[result.Id] = btn;
                _orderedResultButtons.Add(btn);
                stackPanel.Children.Insert(position++, btn);
                if (target.Window is { } iconTarget) _ = LoadWindowIconAsync(btn, iconTarget);
            }
            UpdateResultsScrollBar();
        }

        private async Task LoadWindowIconAsync(Button button, OpenWindowTarget target)
        {
            try
            {
                if (_windowIcons.Count >= 128) _windowIcons.Clear();
                if (!_windowIcons.TryGetValue(target, out var task))
                    _windowIcons[target] = task = OpenWindowIconLoader.LoadAsync(target, _windowIconCancellation.Token);
                var icon = await task;
                if (icon != null && !_isClosing && Equals(button.Tag, target) && button.Parent != null &&
                    button.Content is Grid grid && grid.Children.OfType<Image>().FirstOrDefault() is { } image)
                    image.Source = icon;
            }
            catch (OperationCanceledException) { }
        }

        private static object? ResultTag(WindowSearchTarget target) => target.Window as object ??
            (object?)target.Application ?? (target.Action == null ? null : Tuple.Create(target.Table!, target.Action));

        private void SetWebButtonsVisible(bool visible)
        {
            foreach (var button in new[] { RunasCommandButton, OpenUrlCommandButton, SearchBingCommandButton,
                         SearchBilibiliCommandButton, SearchGoogleCommandButton })
                button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        // 清除所有搜索结果按钮
        private void ClearSearchResultButtons()
        {
            _publishedResultCount = 0;
            UpdateResultsScrollBar();
            foreach (string id in _resultButtons.Keys.ToArray()) RemoveResultButton(id);
            _orderedResultButtons.Clear();
        }

        private void RemoveResultButton(string id)
        {
            if (!_resultButtons.Remove(id, out var button)) return;
            _orderedResultButtons.Remove(button);
            stackPanel.Children.Remove(button);
            button.Click -= Button_Click;
            button.MouseRightButtonDown -= Button_MouseRightButtonDown;
            if (ReferenceEquals(targetButton, button)) targetButton = null;
        }

        /// <summary>
        /// 创建搜索结果按钮
        /// </summary>
        /// <param name="data"> 按钮数据 </param>
        private Button CreateSearchResultButton(ButtonData data, string subtitle, ImageSource? icon = null,
            Shortpad.Models.AppInfo? appInfo = null, bool isAction = false)
        {
            Grid grid = new();
            var image = CreateImage(data.ImagePath, icon, isAction, appInfo != null);
            if (appInfo != null && image is Image bitmap)
                bitmap.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding(nameof(Shortpad.Models.AppInfo.Icon))
                {
                    Source = appInfo,
                    TargetNullValue = LucideIcons.AppWindow
                });
            grid.Children.Add(image);
            grid.Children.Add(CreateSearchResultTextBlock(data)); // 添加标题文本块
            grid.Children.Add(CreateTagTextBlock(subtitle)); // 添加标签文本块
            Button btn = new()
            {
                Style = (Style)FindResource("SearchButtonStyle"),
                Content = grid,
                Tag = data
            }; // 创建按钮
            btn.Click += Button_Click; // 绑定 Click 事件
            btn.MouseRightButtonDown += Button_MouseRightButtonDown; // 绑定右键菜单事件
            return btn; // 返回按钮
        }

        /// <summary>
        /// 创建图像
        /// </summary>
        /// <param name="imagePath"> 图像路径 </param>
        private FrameworkElement CreateImage(string imagePath, ImageSource? icon = null, bool isAction = false, bool bindAppIcon = false)
        {
            ImageSource? source = icon;
            try
            {
                if (source == null && !string.IsNullOrWhiteSpace(imagePath))
                    source = ButtonManager.LoadIconSource(imagePath, 16); // 兼容历史 PNG 路径并复用图标缓存
            }
            catch
            {
            }

            if (source == null)
            {
                source = isAction ? LucideIcons.File : LucideIcons.AppWindow;
            }
            if (!bindAppIcon && IsLucideIconConverter.IsBuiltIn(source))
            {
                var themed = new IconImage { Source = source, Margin = new Thickness(10), Height = 32, Width = 32,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                themed.SetResourceReference(IconImage.ColorProperty, "ImageBrush");
                return themed;
            }
            return new Image
            {
                Source = source,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10),
                Height = 32,
                Width = 32
            };
        }

        /// <summary>
        /// 创建标签文本块
        /// </summary>
        private TextBlock CreateTagTextBlock(string subtitle)
        {
            TextBlock textBlock = new()
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(51, 0, 0, 9),
                Text = "(" + subtitle + ")",
                FontSize = 10
            };
            textBlock.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            return textBlock;
        }

        /// <summary>
        /// 创建搜索结果文本块
        /// </summary>
        /// <param name="data"> 按钮数据 </param>
        private TextBlock CreateSearchResultTextBlock(ButtonData data)
        {
            TextBlock textBlock = new()
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(51, 8, 0, 0),
                FontSize = 16
            };

            // 应用高亮逻辑
            TextBlockHelper.SetHighlight(textBlock, new HighlightTextData
            {
                Text = data.Title,
                Keyword = ScopedSearchQuery.Parse(SearchBox.Text).Text
            });
            return textBlock;
        }

        // 点击按钮执行动作
        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            Button btn = (Button)sender;
            _contextRequest++;
            if (!btn.IsEnabled) return;
            if (btn.Tag is OpenWindowTarget window)
            {
                // 即使搜索窗口已固定，也让选中的窗口回到前台。
                bool wasTopmost = Topmost;
                if (wasTopmost) { _loweredForWindowActivation = true; Topmost = false; }
                if (!OpenWindowSearches.Current.Activate(window))
                {
                    if (wasTopmost) { _loweredForWindowActivation = false; Topmost = true; }
                    actionManager.ShowToast("窗口已关闭或无法激活", ToastType.Warning);
                }
                return;
            }
            if (btn.Tag is ApplicationSearchTarget app)
            {
                if (_launchApplication != null) { await _launchApplication(app); return; }
                var result = await ActionLaunchers.Current.LaunchAsync(new LaunchRequest
                {
                    Kind = app.IsUwp ? LaunchKind.OpenUwpApp : LaunchKind.OpenFile,
                    Location = app.Location
                });
                if (!result.Success) actionManager.ShowToast(result.ErrorMessage ?? "启动失败", ToastType.Error);
                return;
            }
            var tag = (Tuple<string, ButtonData>)btn.Tag; // 提取表名和按钮数据
            var resolved = await ResolveActionAsync(btn, tag);
            if (resolved == null) return;
            var (data, tableName) = resolved.Value;
            if (_execute != null) await _execute(data, tableName);
            else
            {
                if (_originalWindow != null && !AppStateManager.SearchWindowPinned &&
                    (data.ActionType == ActionType.ActionSequence ||
                     data.ActionType == ActionType.LoadPlugin && !string.IsNullOrEmpty(data.Data1) ||
                     data.ActionType == ActionType.TextSnippet && data.Data1 == "paste"))
                    Close();
                await actionManager.DoActionFromUiAsync(data, tableName, _originalWindow, _pasteTarget);
            }
        }

        private async Task<(ButtonData Data, string Table)?> ResolveActionAsync(Button btn, Tuple<string, ButtonData> tag)
        {
            if (_searchService != null && _execute == null)
            {
                (ButtonData Data, string Table)? current;
                try
                {
                    current = await Task.Run(() =>
                    {
                        var index = new ActionIdentityIndex(WindowsSearchService.GetActionSnapshot(CancellationToken.None));
                        return ActionSelectionResolver.Resolve(tag.Item2, tag.Item1, index, new ButtonDatabase().GetButtonDataByID);
                    });
                }
                catch (Exception ex)
                {
                    AppLog.Warn("核对搜索动作失败：" + ex.GetType().Name);
                    return null;
                }
                if (!_isLoaded || !btn.IsEnabled || !Equals(btn.Tag, tag)) return null;
                if (current == null)
                {
                    WindowsSearchService.InvalidateActions();
                    _ = RefreshSearchAsync();
                    return null;
                }
                return current;
            }
            return (tag.Item2, tag.Item1);
        }

        // 右键菜单
        private async void Button_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Button { IsEnabled: true, Tag: Tuple<string, ButtonData> tag } button) return;
            long request = ++_contextRequest;
            var resolved = await ResolveActionAsync(button, tag);
            if (request != _contextRequest || !_isLoaded || resolved is not { } current || !button.IsEnabled) return;
            targetButton = button;
            button.Name = $"{current.Table}{current.Data.ButtonID}";
            button.Tag = Tuple.Create(current.Table, current.Data);
            if (_contextMenu != null) _contextMenu(button, current.Table);
            else buttonManager.OpenMenu(button, "OperationMenu", this, current.Table);
        }

        // 移除按钮
        public void DeleteButton()
        {
            if (targetButton != null)
            {
                string? id = _resultButtons.FirstOrDefault(pair => ReferenceEquals(pair.Value, targetButton)).Key;
                if (id != null)
                {
                    RemoveResultButton(id);
                    _publishedResultCount = _resultButtons.Count;
                    UpdateResultsScrollBar();
                }
                targetButton = null;
            }
        }

        // 滚动条变化
        private void ScrollBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            ScrollViewer.ScrollToVerticalOffset(ScrollBar.Value); // 滚动到指定位置
        }
        private void ScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (ScrollBar == null) return;
            ScrollBar.Maximum = Math.Max(0, ScrollViewer.ScrollableHeight);
            ScrollBar.ViewportSize = ScrollViewer.ViewportHeight; // 设置滚动条视口大小
            ScrollBar.Value = ScrollViewer.VerticalOffset; // 设置滚动条值
            UpdateResultsScrollBar();
        }

        private void UpdateResultsScrollBar()
        {
            if (ScrollBar == null) return;
            bool expanded = _publishedResultCount > CollapsedResultCapacity;
            ScrollViewer.MaxHeight = expanded ? ExpandedResultHeight : CollapsedResultCapacity * ResultRowHeight;
            ScrollBar.Visibility = _resultsHovered && expanded && ScrollViewer.ScrollableHeight > 0
                ? Visibility.Visible : Visibility.Collapsed;
        }

        // 滚动条可见性变化
        private void Grid_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            _resultsHovered = true;
            UpdateResultsScrollBar();
        }
        private void Grid_MouseLeave(object sender, MouseEventArgs e)
        {
            _resultsHovered = false;
            UpdateResultsScrollBar();
        }

        private void CompositionStarted(object sender, TextCompositionEventArgs e)
            => _activeComposition = e.TextComposition;

        private void CompositionUpdated(object sender, TextCompositionEventArgs e)
            => _activeComposition = e.TextComposition;

        private void CompositionCompleted(object sender, TextCompositionEventArgs e)
        {
            if (ReferenceEquals(_activeComposition, e.TextComposition))
                _activeComposition = null;
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            // 输入法组合期间让 IME 处理 Enter。不要标记该按键为已处理。
            if (_activeComposition != null || e.Key == Key.ImeProcessed) return;

            if (ScopedSearchQuery.Parse(SearchBox.Text).Scope != SearchScope.Actions) return;
            if (e.Key == Key.Enter && !string.IsNullOrEmpty(SearchBox.Text)) 
            {
                if (_bingSearch != null) _bingSearch(SearchBox.Text);
                else SearchBingCommandButton_Click(null, null); // 执行搜索
            }
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (_loweredForWindowActivation)
            {
                _loweredForWindowActivation = false;
                Topmost = IsPinned;
            }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (_activeComposition != null || e.Key == Key.ImeProcessed)
            {
                base.OnPreviewKeyDown(e);
                return;
            }
            if (e.Key == Key.F1)
            {
                _helpHeld = true;
                SearchHelp.Visibility = Visibility.Visible;
                e.Handled = true;
                return;
            }
            if (ScopePicker.Visibility == Visibility.Visible && e.Key is Key.Up or Key.Down or Key.Enter)
            {
                if (e.Key == Key.Enter) SelectScope();
                else ScopePicker.SelectedIndex = Math.Clamp(ScopePicker.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, ScopePicker.Items.Count - 1);
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (ScopedSearchQuery.Parse(SearchBox.Text).Scope is SearchScope.ScopePicker or SearchScope.Help)
                    SearchBox.Text = "";
                else Close();
                return;
            }
            if (e.Key is Key.Down or Key.Up && SearchHelp.Visibility != Visibility.Visible)
            {
                var buttons = _orderedResultButtons.Where(b => b.IsEnabled).ToList();
                if (buttons.Count > 0)
                {
                    int index = buttons.FindIndex(b => b.IsKeyboardFocusWithin);
                    int next = e.Key == Key.Down ? Math.Min(index + 1, buttons.Count - 1) : index - 1;
                    if (next < 0) SearchBox.Focus(); else buttons[next].Focus();
                    e.Handled = true;
                    return;
                }
            }
            base.OnPreviewKeyDown(e);
        }

        private void SelectScope()
        {
            if (ScopePicker.SelectedItem is not SearchPrefix prefix) return;
            SearchBox.Text = prefix.Alias + " ";
            SearchBox.CaretIndex = SearchBox.Text.Length;
            SearchBox.Focus();
        }

        private void ScopePicker_MouseLeftButtonUp(object sender, MouseButtonEventArgs e) => SelectScope();

        private void HideHeldHelp()
        {
            _helpHeld = false;
            SearchHelp.Visibility = ScopedSearchQuery.Parse(SearchBox.Text).Scope == SearchScope.Help
                ? Visibility.Visible : Visibility.Collapsed;
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            if (e.Key == Key.F1)
            {
                HideHeldHelp();
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyUp(e);
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            if (e.NewFocus is not DependencyObject next || Window.GetWindow(next) != this) HideHeldHelp();
            base.OnLostKeyboardFocus(e);
        }

        // 清理资源
        protected override void OnClosing(CancelEventArgs e)
        {
            _isClosing = true;
            base.OnClosing(e);
            if (e.Cancel)
            {
                _isClosing = false;
                return;
            }

            _isLoaded = false;
            _contextRequest++;
            HideHeldHelp();
            _searchQueries.Cancel();
            _windowIconCancellation.Cancel();
            _windowIconCancellation.Dispose();
            _windowIcons.Clear();
            ClearSearchResultButtons(); // 解绑并清除按钮
            stackPanel.Children.Clear(); // 清除所有子元素
            targetButton = null; // 置空目标按钮
        }
    }
}
