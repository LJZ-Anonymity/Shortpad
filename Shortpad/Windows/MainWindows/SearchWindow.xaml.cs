using VisualTreeHelper = System.Windows.Media.VisualTreeHelper;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Shortpad.Contracts.Models;
using Shortpad.Services.Search;
using Shortpad.Search;
using Shortpad.Contracts.Launching;
using Shortpad.Managers.Platform;
using System.Windows.Controls;
using Shortpad.Helpers.Common;
using System.Threading.Tasks;
using Shortpad.Database.Core;
using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Input;
using Shortpad.Helpers.UI;
using System.Diagnostics;
using Shortpad.Managers;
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

        private const string PlaceholderText = "开始搜索...";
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
        private bool _isLoaded = false;
        private readonly DebouncedQueryCoordinator<IReadOnlyList<SearchResult<WindowSearchTarget>>> _searchQueries = new();
        private readonly WindowsSearchService? _searchService;
        private readonly Func<ApplicationSearchTarget, Task>? _launchApplication;
        private bool _observingApplications;
        private TextComposition? _activeComposition;
        public Button targetButton;
        public SearchWindow() : this(LookupActions, null, null, null, true)
        {
            _searchService = new WindowsSearchService();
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
            TextCompositionManager.AddPreviewTextInputStartHandler(SearchBox, CompositionStarted);
            TextCompositionManager.AddPreviewTextInputUpdateHandler(SearchBox, CompositionUpdated);
            TextCompositionManager.AddPreviewTextInputHandler(SearchBox, CompositionCompleted);
            SearchBox.LostKeyboardFocus += (_, _) => _activeComposition = null;
        }

        private static List<(ButtonData Data, string TableName)> LookupActions(string keyword, CancellationToken token)
        {
            using var database = new ButtonDatabase();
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

            bool isSearchBoxEmpty = string.IsNullOrWhiteSpace(SearchBox.Text) || SearchBox.Text == "开始搜索..."; // 是否搜索框为空
            buttons.ForEach(button => button.Visibility = isSearchBoxEmpty ? Visibility.Collapsed : Visibility.Visible); // 更新按钮可见性
        }

        // 当窗口失去焦点时关闭窗口。
        private void SearchWindow_Deactivated(object sender, EventArgs e)
        {
            if (!AppStateManager.SearchWindowPinned && !buttonManager.isClosing)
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

        private async Task ObserveApplicationsAsync()
        {
            if (_observingApplications || _searchService?.UsesSystemApplications != true) return;
            _observingApplications = true;
            try
            {
                await WindowsSearchService.EnsureApplicationsAsync();
                if (_isLoaded && !string.IsNullOrWhiteSpace(SearchBox.Text))
                    await RefreshSearchAsync();
            }
            catch (Exception ex) { Debug.WriteLine($"Application index failed: {ex.GetType().Name}"); }
        }

        private async Task RefreshSearchAsync()
        {
            if (!_isLoaded)
                return;

            UpdateButtonVisibility();
            UpdateSearchUrl();
            ClearSearchResultButtons(); // 旧查询的按钮不再可点击
            string keyword = SearchBox.Text;
            if (string.IsNullOrWhiteSpace(keyword) || keyword == PlaceholderText)
            {
                _searchQueries.Cancel();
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
                        _ = ObserveApplicationsAsync();
                    }
                });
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
            foreach (var result in results.Reverse())
            {
                var target = result.Value;
                var data = target.Action ?? new ButtonData { Title = result.Title };
                var btn = CreateSearchResultButton(data, result.Subtitle);
                if (target.Application is { } app)
                {
                    btn.Tag = app;
                    btn.MouseRightButtonDown -= Button_MouseRightButtonDown;
                }
                else
                {
                    btn.Name = $"{target.Table}{data.ButtonID}";
                    btn.Tag = new Tuple<string, ButtonData>(target.Table!, data);
                }
                stackPanel.Children.Insert(0, btn);
            }
        }

        // 清除所有搜索结果按钮
        private void ClearSearchResultButtons()
        {
            stackPanel.Children.OfType<Button>()
                .Where(btn => btn.Tag?.ToString() != "DefaultButton")
                .ToList()
                .ForEach(btn =>
                {
                    stackPanel.Children.Remove(btn);
                    btn.Click -= Button_Click; // 解绑 Click 事件
                    btn.MouseRightButtonDown -= Button_MouseRightButtonDown; // 解绑右键菜单事件
                });
        }

        /// <summary>
        /// 创建搜索结果按钮
        /// </summary>
        /// <param name="data"> 按钮数据 </param>
        private Button CreateSearchResultButton(ButtonData data, string subtitle)
        {
            Grid grid = new();
            grid.Children.Add(CreateImage(data.ImagePath)); // 添加图像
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
        private Image CreateImage(string imagePath)
        {
            ImageSource? source = null;
            try
            {
                source = ButtonManager.LoadIconSource(imagePath, 16); // 兼容历史 PNG 路径并复用图标缓存
            }
            catch
            {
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
            return new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(51, 0, 0, 9),
                Foreground = Brushes.LightGray,
                Text = "(" + subtitle + ")",
                FontSize = 10
            };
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
                Keyword = SearchBox.Text.Trim()
            });
            return textBlock;
        }

        // 点击按钮执行动作
        private async void Button_Click(object sender, RoutedEventArgs e)
        {
            Button btn = (Button)sender;
            if (btn.Tag is ApplicationSearchTarget app)
            {
                if (_launchApplication != null) { await _launchApplication(app); return; }
                var result = await new ProcessActionLauncher().LaunchAsync(new LaunchRequest
                {
                    Kind = app.IsUwp ? LaunchKind.OpenUwpApp : LaunchKind.OpenFile,
                    Location = app.Location
                });
                if (!result.Success) actionManager.ShowToast(result.ErrorMessage ?? "启动失败", ToastType.Error);
                return;
            }
            var tag = (Tuple<string, ButtonData>)btn.Tag; // 提取表名和按钮数据
            string tableName = tag.Item1; // 表名
            ButtonData data = tag.Item2; // 按钮数据
            if (_execute != null) await _execute(data, tableName);
            else await actionManager.DoActionAsync(data, tableName); // 执行动作并传递表名
        }

        // 右键菜单
        private void Button_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            targetButton = (Button)sender;
            var tag = (Tuple<string, ButtonData>)targetButton.Tag; // 提取表名和按钮数据
            var data = (ButtonData)tag.Item2; // 按钮数据
            string tableName = tag.Item1; // 表名
            if (_contextMenu != null) _contextMenu(targetButton, tableName);
            else buttonManager.OpenMenu(sender, "OperationMenu", this, tableName); // 使用表名
        }

        // 移除按钮
        public void DeleteButton()
        {
            if (targetButton != null)
            {
                stackPanel.Children.Remove(targetButton);
                targetButton.Click -= Button_Click; // 解绑 Click 事件
                targetButton.MouseRightButtonDown -= Button_MouseRightButtonDown; // 解绑右键菜单事件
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
            ScrollBar.Maximum = ScrollViewer.ExtentHeight - ScrollViewer.ViewportHeight; // 设置滚动条最大值
            ScrollBar.ViewportSize = ScrollViewer.ViewportHeight; // 设置滚动条视口大小
            ScrollBar.Value = ScrollViewer.VerticalOffset; // 设置滚动条值
        }

        // 滚动条可见性变化
        private void Grid_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            ScrollBar.Visibility = stackPanel.Children.Count > 8 ? Visibility.Visible : Visibility.Collapsed; // 设置滚动条可见性
        }
        private void Grid_MouseLeave(object sender, MouseEventArgs e)
        {
            ScrollBar.Visibility = Visibility.Collapsed; // 设置滚动条可见性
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
            // Let the IME process Enter while composing. Do not mark the key handled.
            if (_activeComposition != null || e.Key == Key.ImeProcessed) return;

            if (e.Key == Key.Enter && !string.IsNullOrEmpty(SearchBox.Text)) 
            {
                if (_bingSearch != null) _bingSearch(SearchBox.Text);
                else SearchBingCommandButton_Click(null, null); // 执行搜索
            }
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        // 清理资源
        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel)
                return;

            _isLoaded = false;
            _searchQueries.Cancel();
            ClearSearchResultButtons(); // 解绑并清除按钮
            stackPanel.Children.Clear(); // 清除所有子元素
            targetButton = null; // 置空目标按钮
        }
    }
}
