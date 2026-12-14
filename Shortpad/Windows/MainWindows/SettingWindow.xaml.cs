using Shortpad.UserControls.SettingWindow.AuxiliaryFunctions;
using Shortpad.UserControls.SettingWindow.BasicSettings;
using Shortpad.UserControls.SettingWindow.Tools;
using Shortpad.Database.SettingRepositories;
using Shortpad.Helpers.Platform;
using Shortpad.Contracts.Models;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Threading.Tasks;
using Shortpad.Database.Core;
using System.ComponentModel;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Media;
using Shortpad.Helpers.UI;
using System.Diagnostics;
using System.Reflection;
using Shortpad.Managers;
using Microsoft.Win32;
using System.Windows;
using System.IO;

namespace Shortpad.Windows.MainWindows
{
    public partial class SettingWindow : Window
    {
        public readonly SettingManager _settingManager = new();
        private bool _hasAppliedSettings = false; // 是否已经应用过设置

        public SettingWindow()
        {
            InitializeComponent();
            AppThemeHelper.AttachWindow(this);
            InitializePageMappings(); // 初始化页面编码与动作的映射
        }

        #region 窗口生命周期

        // 初始化窗口
        private async void SettingWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await _settingManager.CacheOriginalSettingsAsync(); // 缓存原始设置
            var Convention = SettingDatabase.GetAllConventions().FirstOrDefault(); // 获取设置信息
            if (Convention.RememberLastPage)
                NavigateAndHighlight(Convention.LastPage); // 设置上一次关闭时的状态
            else
            {
                BasicSettings_Click(null, null); // 显示常规设置面板
                Convention_Click(null, null); // 显示常规设置
            }

            CancelSettingsButton.Visibility = Visibility.Hidden; // 初始化时隐藏撤销按钮，因为还没有修改
        }

        // 关闭窗口时保存最后打开的页面
        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            SaveLastPage(); // 保存最后打开的页面
        }

        // 关闭窗口前，释放资源
        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e); // 调用基类的 OnClosed 方法
            foreach (var child in MenuGrid.Children.OfType<StackPanel>()) // 清理用户控件
            {
                child.Children.Clear();
            }
            ResultGrid.Children.Clear();

            Task.Run(() =>
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized);
            }); // 在后台线程异步执行垃圾回收
        }

        #endregion

        #region 设置保存与撤销

        // 撤销修改
        private async void CancelSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            _settingManager.RestoreOriginalSettings(); // 恢复原始设置
            RefreshCurrentSettingsDisplay(); // 刷新当前显示的界面
            await SaveSettingsAsync(); // 只保存设置，不显示信息
            CancelSettingsButton.Visibility = Visibility.Hidden; // 设置已恢复，隐藏撤销按钮
            AppStateManager.NotifyConventionsChanged(); // 恢复后同样要让主窗重新加载常规设置
            RefreshTrayIconForBothStates(); // 保存设置后刷新托盘图标
        }

        // 应用设置
        private async void ApplySettings(object sender, RoutedEventArgs e)
        {
            _hasAppliedSettings = true; // 标记已经应用过设置
            if (_settingManager.IsSettingsChanged()) // 检查是否需要显示撤销按钮
            {
                CancelSettingsButton.Visibility = Visibility.Visible;
            }

            var result = await SaveSettingsAsync(); // 保存设置并获取结果
            ShowSaveResultMessage(result); // 显示保存结果信息

            // 通知主窗常规设置已变，使其打脏位并重新加载（面板标题依赖这条链路）
            AppStateManager.NotifyConventionsChanged();

            RefreshTrayIconForBothStates(); // 保存设置后刷新托盘图标
        }

        /// <summary>
        /// 异步保存设置
        /// </summary>
        private async Task<(bool autostartSuccess, string? autostartError, bool settingsLoadSuccess)> SaveSettingsAsync()
        {
            return await Task.Run(() =>
            {
                bool autostartSuccess = true; // 开机自启动设置成功标志
                string? autostartError = null;

                var convention = SettingDatabase.GetAllConventions().FirstOrDefault(); // 获取设置信息
                bool originalAutoStart = convention?.AutoStart ?? false; // 保存原始的开机自启动设置
                bool newAutoStart = _settingManager.conventions?.AutoStart ?? false; // 新的开机自启动设置

                if (originalAutoStart != newAutoStart) // 更新开机自启动设置
                {
                    autostartSuccess = AutoStartHelper.SetAutoStart(newAutoStart, out autostartError);
                }

                if (_settingManager.conventions != null)
                {
                    SettingDatabase.ApplyConventionSettings(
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
                    ConventionRepository.UpdatePanelTitle(_settingManager.conventions.PanelTitle);
                }

                if (_settingManager.openMainWindowConditions != null)
                {
                    SettingDatabase.ApplyOpenMainWindowSettings(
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
                    BlacklistRepository.UpdateSetting(blacklistSetting);
                } // 更新黑名单设置

                bool settingsLoadSuccess = true; // 设置加载成功标志
                try
                {
                    AppStateManager.LoadSettings(); // 刷新弹出面板设置
                }
                catch
                {
                    settingsLoadSuccess = false; // 设置加载失败
                }

                return (autostartSuccess, autostartError, settingsLoadSuccess);
            });
        }

        /// <summary>
        /// 显示保存结果消息
        /// </summary>
        private void ShowSaveResultMessage((bool autostartSuccess, string? autostartError, bool settingsLoadSuccess) result)
        {
            string message;
            if (!result.autostartSuccess)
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

        #region 页面导航与管理

        #region 页面编码映射
        // 统一页面编码常量（每个编码唯一对应一个页面/动作）
        private const int CODE_CONVENTION = 111;
        private const int CODE_OPEN_MAIN_WINDOW = 121;
        private const int CODE_FUNCTION_SHORTCUTS = 131;
        private const int CODE_BLACKLIST = 141;
        private const int CODE_APPEARANCE = 151;
        private const int CODE_ABOUT = 161;
        private const int CODE_ABOUT_PRIVACY = 162;
        private const int CODE_MCP_SETTINGS = 211;
        private const int CODE_MANAGE_EXTENSIONS = 311;

        // 编码 -> 打开页面动作
        private Dictionary<int, Action> _codeToOpenAction;
        // 页面类型 -> 编码（基础映射，必要时在获取时做特殊处理）
        private Dictionary<Type, int> _typeToCode;
        // 左侧按钮Name -> 编码（用于搜索结果跳转等场景）
        private Dictionary<string, int> _buttonNameToCode;

        private void InitializePageMappings()
        {
            _codeToOpenAction = new Dictionary<int, Action>
            {
                { CODE_CONVENTION, () => Convention_Click(null, null) },
                { CODE_OPEN_MAIN_WINDOW, () => OpenMainWindow_Click(null, null) },
                { CODE_FUNCTION_SHORTCUTS, () => FunctionShortcutKeys_Click(null, null) },
                { CODE_BLACKLIST, () => Blacklist_Click(null, null) },
                { CODE_APPEARANCE, () => Appearance_Click(null, null) },
                { CODE_ABOUT, () => AboutShortpad_Click(null, null) },
                { CODE_ABOUT_PRIVACY, () => { AboutShortpad_Click(null, null); if (ResultGrid.Children.OfType<AboutShortpadControl>().FirstOrDefault() is AboutShortpadControl g) g.Privacy_StatementButton_Click(null, null); } },
                { CODE_MCP_SETTINGS, () => MCPSettings_Click(null, null) },
                { CODE_MANAGE_EXTENSIONS, () => ManageExtensions_Click(null, null) }
            };

            _typeToCode = new Dictionary<Type, int>
            {
                { typeof(ConventionControl), CODE_CONVENTION },
                { typeof(OpenMainWindowControl), CODE_OPEN_MAIN_WINDOW },
                { typeof(FunctionShortcutKeysControl), CODE_FUNCTION_SHORTCUTS },
                { typeof(BlacklistControl), CODE_BLACKLIST },
                { typeof(AppearanceControl), CODE_APPEARANCE },
                { typeof(AboutShortpadControl), CODE_ABOUT },
                { typeof(McpControl), CODE_MCP_SETTINGS },
                { typeof(ExtensionManagementControl), CODE_MANAGE_EXTENSIONS }
            };

            _buttonNameToCode = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "Convention", CODE_CONVENTION },
                { "OpenMainWindow", CODE_OPEN_MAIN_WINDOW },
                { "FunctionShortcutKeys", CODE_FUNCTION_SHORTCUTS },
                { "Blacklist", CODE_BLACKLIST },
                { "Appearance", CODE_APPEARANCE },
                { "AboutShortpad", CODE_ABOUT },
                { "MCPSettings", CODE_MCP_SETTINGS },
                { "ManageExtensions", CODE_MANAGE_EXTENSIONS }
            };
        }

        /// <summary>
        /// 高亮所属一级菜单并导航到页面编码
        /// </summary>
        /// <param name="code">页面编码</param>
        private void NavigateAndHighlight(int code)
        {
            switch (code / 100)
            {
                case 1:
                    BasicSettings_Click(null, null);
                    break;
                case 2:
                    Auxiliary_Functions_Click(null, null);
                    break;
                case 3:
                    Tools_Click(null, null);
                    break;
                default:
                    BasicSettings_Click(null, null);
                    break;
            }
            NavigateToPageCode(code);
        }
        
        /// <summary>
        /// 根据编码导航到对应页面
        /// </summary>
        /// <param name="code"> 页面编码 </param>
        private void NavigateToPageCode(int code)
        {
            if (_codeToOpenAction != null && _codeToOpenAction.TryGetValue(code, out var action))
            {
                action?.Invoke();
            }
            else
            {
                // 默认回退到常规设置页面
                Convention_Click(null, null);
            }
        }
        #endregion

        #region 页面加载与状态记忆

        #endregion

        #region 页面状态保存

        // 保存最后打开的页面
        public void SaveLastPage()
        {
            int lastpage = GetCurrentPageCode();
            SettingDatabase.RecordLastPage(lastpage); // 保存最后打开的页面
        }

        /// <summary>
        /// 获取当前页面代码
        /// </summary>
        private int GetCurrentPageCode()
        {
            UIElement childElement = GetMainContentElement();
            if (childElement == null) return 0;
            return GetPageCodeByElementType(childElement); // 检查子元素的类型并返回对应的代码
        }

        /// <summary>
        /// 获取主内容区域的元素
        /// </summary>
        private UIElement GetMainContentElement()
        {
            foreach(UIElement child in ResultGrid.Children)
            {
                if (child is Rectangle || child is Grid) continue; // 跳过 Rectangle 和 Grid 元素
                return child; // 获取第一个子元素
            }
            return null;
        }

        /// <summary>
        /// 根据元素类型获取页面代码
        /// </summary>
        /// <param name="element">UI元素</param>
        private int GetPageCodeByElementType(UIElement element)
        {
            if (element == null) return 0;
            var type = element.GetType();
            if (_typeToCode != null && _typeToCode.TryGetValue(type, out var code))
            {
                // About 页面需要根据隐私声明可见性返回特殊编码
                if (type == typeof(AboutShortpadControl))
                {
                    var grid = VisualHelper.FindGridByName(element, "Privacy_StatementButtonGrid");
                    if (grid != null && grid.Visibility == Visibility.Visible)
                        return CODE_ABOUT_PRIVACY;
                }
                return code;
            }
            return 0;
        }

        #endregion

        #region 界面刷新与更新

        /// <summary>
        /// 刷新当前显示的设置界面
        /// </summary>
        private void RefreshCurrentSettingsDisplay()
        {
            // 获取当前显示的设置界面
            UIElement childElement = GetMainContentElement();
            if (childElement == null) return;

            // 根据当前显示的界面类型刷新显示
            ResultGrid.Children.Remove(childElement);
            ReopenCurrentPage(childElement);
        }

        /// <summary>
        /// 重新打开当前页面
        /// </summary>
        /// <param name="currentElement">当前页面元素</param>
        private void ReopenCurrentPage(UIElement currentElement)
        {
            if (currentElement is ConventionControl)
            {
                Convention_Click(null, null);
            }
            else if (currentElement is OpenMainWindowControl)
            {
                OpenMainWindow_Click(null, null);
            }
            else if (currentElement is BlacklistControl)
            {
                Blacklist_Click(null, null);
            }
            else if (currentElement is AppearanceControl)
            {
                Appearance_Click(null, null);
            }
            else if (currentElement is AboutShortpadControl)
            {
                AboutShortpad_Click(null, null);
            }
        }

        #endregion

        #region 辅助工具方法

        /// <summary>
        /// 通用打开自定义控件方法（辅助工具方法）
        /// </summary>
        private void OpenCustomGrid(RadioButton button, UserControl grid, Grid resultGrid, Visibility settingButtonsGridVisibility = Visibility.Visible)
        {
            if (grid is FrameworkElement fe) // 如果grid是FrameworkElement类型
                fe.Name = grid.GetType().Name; // 设置grid的名称
            _settingManager.ButtonStyle2_Click(button, grid, resultGrid); // 设置Button类型2样式
            SettingButtonsGrid.Visibility = settingButtonsGridVisibility; // 设置SettingButtonsGrid的可见性
        }

        #endregion

        #endregion

        #region 基础设置

        // 基础设置
        private void BasicSettings_Click(object sender, RoutedEventArgs e)
        {
            _settingManager.ButtonStyle1_Click(BasicSettingsStackPanel, BasicSettings, MenuGrid);
        }


        // 基础设置-常规
        private void Convention_Click(object sender, RoutedEventArgs e)
        {
            OpenCustomGrid(Convention, new ConventionControl(this), ResultGrid);
        }

        // 基础设置-弹出面板
        private void OpenMainWindow_Click(object sender, RoutedEventArgs e)
        {
            var OpenMainWindowControl = new OpenMainWindowControl(this) { Name = "OpenMainWindowControl" }; // 创建弹出面板设置Grid
            OpenCustomGrid(OpenMainWindow, OpenMainWindowControl, ResultGrid); // 设置Button类型2样式
            SettingButtonsGrid.Visibility = Visibility.Visible; // 设置SettingButtonsGrid可见性
        }

        // 基础设置-功能快捷键
        private void FunctionShortcutKeys_Click(object sender, RoutedEventArgs e)
        {
            OpenCustomGrid(FunctionShortcutKeys, new FunctionShortcutKeysControl(this), ResultGrid);
        }

        // 基础设置-黑名单
        private void Blacklist_Click(object sender, RoutedEventArgs e)
        {
            OpenCustomGrid(Blacklist, new BlacklistControl(this), ResultGrid);
        }

        // 基础设置-外观
        private void Appearance_Click(object sender, RoutedEventArgs e)
        {
            // 主题标签的高亮由 AppearanceControl 在初始化完成后自行同步（见 SyncThemeTabWithActiveTheme）。
            // 这里不要再调用切换方法：控件此刻才刚构造，初始化被推迟到 DispatcherPriority.Loaded，
            // 提前切换既没有可写的控件，也会被随后的初始化按当前主题重新加载覆盖掉。
            OpenCustomGrid(Appearance, new AppearanceControl(this), ResultGrid);
        }

        // 基础设置-关于Shortpad
        private void AboutShortpad_Click(object sender, RoutedEventArgs e)
        {
            OpenCustomGrid(AboutShortpad, new AboutShortpadControl(this), ResultGrid, Visibility.Collapsed);
            // 下面的特殊逻辑可以保留
            var Convention = SettingDatabase.GetAllConventions().FirstOrDefault(); // 获取设置信息
            if (Convention.RememberLastPage && Convention.LastPage % 10 == 2) 
            {
                if (ResultGrid.Children.OfType<AboutShortpadControl>().FirstOrDefault() is AboutShortpadControl aboutControl)
                    aboutControl.Privacy_StatementButton_Click(null, null); // 显示隐私声明
            }
        }

        #endregion

        #region 辅助功能

        // 辅助功能
        private void Auxiliary_Functions_Click(object sender, RoutedEventArgs e)
        {
            _settingManager.ButtonStyle1_Click(Auxiliary_FunctionsStackPanel, Auxiliary_Functions, MenuGrid);
        }

        // 辅助功能-设置MCP
        private void MCPSettings_Click(object sender, RoutedEventArgs e)
        {
            OpenCustomGrid(MCPSettings, new McpControl(), ResultGrid, Visibility.Collapsed);
        }

        #endregion

        #region 工具
        // 工具
        private void Tools_Click(object sender, RoutedEventArgs e)
        {
            _settingManager.ButtonStyle1_Click(ToolsStackPanel, Tools, MenuGrid);
        }

        // 工具-管理扩展
        private void ManageExtensions_Click(object sender, RoutedEventArgs e)
        {
            OpenCustomGrid(ManageExtensions, new ExtensionManagementControl(), ResultGrid, Visibility.Visible);
        }

        #endregion

        #region 搜索与高亮

        // 点击按钮清空搜索
        private void ClearSearchTextBoxButton_Click(object sender, RoutedEventArgs e)
        {
            SearchBox.Text = ""; // 清空搜索框
        }

        /// <summary>
        /// 克隆一个按钮（用于Popup搜索结果），并设置高亮关键字
        /// </summary>
        private RadioButton CloneButton(RadioButton original, string keyword = "")
        {
            var newBtn = new RadioButton
            {
                Content = CloneButtonContent(original.Content, keyword), // 克隆Content并高亮
                HorizontalAlignment = original.HorizontalAlignment,
                VerticalAlignment = original.VerticalAlignment,
                ToolTip = original.ToolTip,
                Padding = original.Padding,
                Margin = original.Margin,
                Style = original.Style, // 沿用原按钮的样式（悬停色、选中色随样式带过来）
                Tag = original.Name // 用于后续识别按钮类型
            };
            SideBarButton.SetIcon(newBtn, SideBarButton.GetIcon(original)); // 附加属性不会随样式复制，图标要单独复制
            newBtn.Click += SearchResultButton_Click; // 绑定点击事件，点击后跳转到对应设置页
            return newBtn;
        }

        /// <summary>
        /// 克隆按钮的Content（主入口，根据类型分发）
        /// </summary>
        private object CloneButtonContent(object content, string keyword = "")
        {
            if (content is string text) // 现在的按钮内容是纯文字：生成带高亮的TextBlock
            {
                var tb = new TextBlock();
                TextBlockHelper.SetHighlight(tb, new HighlightTextData
                {
                    Text = text,
                    Keyword = keyword
                });
                return tb;
            }
            if (content is Grid grid) // 兼容旧写法
                return CloneGridContent(grid, keyword);
            return content; // 其它类型直接返回
        }

        /// <summary>
        /// 克隆Grid及其所有子元素（Image、TextBlock等）
        /// </summary>
        /// <param name="grid">原始Grid</param>
        /// <param name="keyword">需要高亮的关键字</param>
        private Grid CloneGridContent(Grid grid, string keyword)
        {
            var newGrid = new Grid { Width = grid.Width };
            foreach (var child in grid.Children)
            {
                if (child is Image img)
                    newGrid.Children.Add(CloneImageContent(img)); // 克隆Image控件
                else if (child is TextBlock tb)
                    newGrid.Children.Add(CloneTextBlockContent(tb, keyword)); // 克隆TextBlock并高亮
            }
            return newGrid;
        }

        /// <summary>
        /// 克隆Image控件，复制其常用属性
        /// </summary>
        /// <param name="img">原始Image控件</param>
        private Image CloneImageContent(Image img)
        {
            return new Image
            {
                Source = img.Source,
                Width = img.Width,
                Height = img.Height,
                Margin = img.Margin,
                HorizontalAlignment = img.HorizontalAlignment,
                VerticalAlignment = img.VerticalAlignment
            };
        }

        /// <summary>
        /// 克隆TextBlock控件，并用TextBlockHelper高亮关键字
        /// </summary>
        /// <param name="tb">原始TextBlock控件</param>
        /// <param name="keyword">需要高亮的关键字</param>
        private TextBlock CloneTextBlockContent(TextBlock tb, string keyword)
        {
            var newTb = new TextBlock
            {
                Margin = tb.Margin,
                HorizontalAlignment = tb.HorizontalAlignment,
                VerticalAlignment = tb.VerticalAlignment
            };
            // 设置高亮
            TextBlockHelper.SetHighlight(newTb, new HighlightTextData
            {
                Text = tb.Text,
                Keyword = keyword
            });
            return newTb;
        }

        // Popup中副本按钮的点击事件，根据Tag跳转到对应设置页面
        private void SearchResultButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton btn && btn.Tag is string btnName)
            {
                SearchResultPopup.IsOpen = false; // 关闭Popup
                int pageCode = 0;
                if (_buttonNameToCode != null)
                {
                    _buttonNameToCode.TryGetValue(btnName, out pageCode);
                }
                if (pageCode != 0)
                {
                    NavigateAndHighlight(pageCode);
                }
            }
        }

        /// <summary>
        /// 搜索框内容变化事件，动态生成高亮的按钮副本并显示在Popup中
        /// </summary>
        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            string keyword = SearchBox.Text.Trim(); // 获取搜索框输入的关键字
            if (string.IsNullOrEmpty(keyword)) // 如果关键字为空，关闭Popup并返回
            {
                SearchResultPopup.IsOpen = false; // 关闭Popup
                return;
            }

            SearchResultPanel.Children.Clear(); // 清空原有按钮
            foreach (var stackPanel in MenuGrid.Children.OfType<StackPanel>()) // 遍历菜单栏的StackPanel
            {
                foreach (var child in stackPanel.Children) // 遍历StackPanel的子元素
                {
                    RadioButton btn = (RadioButton)child; // 获取Button
                    string text = btn.Content as string; // 获取Button内的文本
                    if (text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0) // 如果文本包含关键字，克隆按钮并添加到Popup中
                    {
                        var clone = CloneButton(btn, keyword); // 克隆按钮并高亮关键字
                        SearchResultPanel.Children.Add(clone); // 添加到Popup中
                    }
                }
            }
            SearchResultPopup.IsOpen = SearchResultPanel.Children.Count > 0; // 如果有按钮，打开Popup
        }

        #endregion
    }
    public static class SideBarButton
    {
        // 图标
        public static readonly DependencyProperty IconProperty =
            DependencyProperty.RegisterAttached("Icon", typeof(ImageSource), typeof(SideBarButton), new PropertyMetadata(null));
        public static ImageSource GetIcon(DependencyObject obj) => (ImageSource)obj.GetValue(IconProperty);
        public static void SetIcon(DependencyObject obj, ImageSource value) => obj.SetValue(IconProperty, value);

        // 悬停色
        public static readonly DependencyProperty HoverBrushProperty =
            DependencyProperty.RegisterAttached("HoverBrush", typeof(Brush), typeof(SideBarButton), new PropertyMetadata(null));
        public static Brush GetHoverBrush(DependencyObject obj) => (Brush)obj.GetValue(HoverBrushProperty);
        public static void SetHoverBrush(DependencyObject obj, Brush value) => obj.SetValue(HoverBrushProperty, value);

        // 选中色
        public static readonly DependencyProperty SelectedBrushProperty =
            DependencyProperty.RegisterAttached("SelectedBrush", typeof(Brush), typeof(SideBarButton), new PropertyMetadata(null));
        public static Brush GetSelectedBrush(DependencyObject obj) => (Brush)obj.GetValue(SelectedBrushProperty);
        public static void SetSelectedBrush(DependencyObject obj, Brush value) => obj.SetValue(SelectedBrushProperty, value);
        public static readonly DependencyProperty IconTintBrushProperty =
            DependencyProperty.RegisterAttached("IconTintBrush", typeof(Brush), typeof(SideBarButton),
                new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits));

        public static void SetIconTintBrush(DependencyObject d, Brush value) => d.SetValue(IconTintBrushProperty, value);
        public static Brush GetIconTintBrush(DependencyObject d) => (Brush)d.GetValue(IconTintBrushProperty);
    }
}