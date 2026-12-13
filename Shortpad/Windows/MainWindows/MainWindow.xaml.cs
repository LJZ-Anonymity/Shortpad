using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using DragEventArgs = System.Windows.DragEventArgs;
using Application = System.Windows.Application;
using Button = System.Windows.Controls.Button;
using Binding = System.Windows.Data.Binding;
using Panel = System.Windows.Controls.Panel;
using System.Windows.Controls.Primitives;
using System.Runtime.CompilerServices;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Shortpad.Windows.AddWindows;
using Shortpad.Contracts.Models;
using Shortpad.Helpers.Platform;
using System.Windows.Controls;
using Shortpad.UI.Converters;
using System.Threading.Tasks;
using Shortpad.Windows.Menus;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Forms;
using Shortpad.Helpers.UI;
using Shortpad.Managers;
using System.Windows;
using System.IO;

namespace Shortpad.Windows.MainWindows
{
    public partial class MainWindow : Window
    {
        #region 字段与构造

        // 常量定义
        private const string DEFAULT_STYLE = MainWindowViewModel.DefaultTable;
        private const string GLOBAL_STYLE = MainWindowViewModel.GlobalTable;

        private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;
        private SolidColorBrush SelectedBrush => ViewModel!.SelectedBrush;
        private SolidColorBrush UnSelectedBrush => ViewModel!.UnSelectedBrush;
        public bool ShouldCenterAtMouseOnShow { get; set; } = false; // 本次唤起是否需要居中到鼠标
        public bool ShouldCenterOnScreenOnShow { get; set; } = false; // 本次唤起是否需要居中屏幕
        public bool IsHiddenOrInvisible => _isSilentlyHidden || !IsVisible;
        public FrameworkElement VisibleArea => ViewBorder; // 真实可见区域

        private readonly CancellationTokenSource cancellationTokenSource = new(); // 取消后台任务的令牌源
        private Shortpad.Models.Settings.Appearance? _latestAppearance;
        private readonly ConditionalWeakTable<Button, ActionSlotViewModel> SlotByButton = new();
        public readonly ButtonManager buttonManager = new();
        private readonly IconManager iconManager = new();
        private readonly HashSet<string> _dirty = new();
        private readonly object _dirtyLock = new();
        private bool isInitialized = false; // 初始化标志
        private bool _isShutdown = false; // 资源是否已释放
        private bool _isSilentlyHidden;
        private bool _refreshScheduled; // 刷新调度中
        private bool _isSelfTriggered; // 自身触发标志
        private string CommonStyle => ViewModel?.Common.Table ?? DEFAULT_STYLE;

        public MainWindow() => InitializeComponent();

        #endregion

        #region 初始化与入口

        /// <summary>
        /// 初始化主窗口
        /// </summary>
        public void Initialize()
        {
            if (isInitialized || _isShutdown) return;
            isInitialized = true;

            var vm = CreateViewModel();
            iconManager.SetImageWithGifSupport(BackgroundImage, vm.BackgroundImagePath);
            InitializePageGrids(vm);
        }

        public async Task InitializeAsync()
        {
            if (isInitialized || _isShutdown) return;
            isInitialized = true;

            var vm = CreateViewModel();
            string style = vm.ResolveCommonTable(AppStateManager.CommonState);
            var bgTask = iconManager.LoadBackgroundAsync(vm.BackgroundImagePath);
            await Task.WhenAll(ButtonManager.PrewarmAsync(style, vm.ButtonSize), bgTask);
            if (_isShutdown) return;

            iconManager.ApplyBackground(BackgroundImage, await bgTask, vm.BackgroundImagePath);
            InitializePageGrids(vm);
        }

        private MainWindowViewModel CreateViewModel()
        {
            var vm = new MainWindowViewModel(new MainWindowDataSource(), AppStateManager.IsDarkMode,
                AppStateManager.MainWindowPinned, AppStateManager.Locked);
            DataContext = vm;
            return vm;
        }

        public void PrewarmFirstShow()
        {
            if (_isShutdown || IsVisible) return;

            _isSilentlyHidden = true;
            bool oldShowActivated = ShowActivated;
            ShowActivated = false; // 不抢焦点
            Opacity = 0;
            IsHitTestVisible = false;

            Show();
            UpdateLayout();// 把首次布局也做掉

            ShowActivated = oldShowActivated;
        }

        /// <summary>
        /// 通用类型改变事件
        /// </summary>
        public void OnCommonStyleChanged(string style)
        {
            if (ViewModel is not { } vm) return;
            vm.Common.OpenScene(vm.ResolveCommonTable(style));
            vm.IsLocked = AppStateManager.Locked;
            RenderRegion(vm.Common, rebuild: true);
        }

        private void InitializePageGrids(MainWindowViewModel vm)
        {
            vm.Global.OpenScene(GLOBAL_STYLE);
            vm.Common.OpenScene(vm.ResolveCommonTable(AppStateManager.CommonState));
            RenderRegion(vm.Global, rebuild: true);
            RenderRegion(vm.Common, rebuild: true);
            SubscribeStateEvents();
        }

        // 设置窗口状态
        private void SetMainWindowState()
        {
            WindowHelper.SetWindowTopmost(this); // 设置窗口置顶
        }

        /// <summary>
        /// 初始化窗口位置
        /// </summary>
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            if (ShouldCenterAtMouseOnShow)
            {
                // 首次显示时布局可能尚未完成，强制同步布局，确保 ViewBorder 有正确的可见矩形
                try { UpdateLayout(); } catch { }

                WindowHelper.SetWindowCenterAtMouse(this, GetFunctionBarCenterOffsetFromTop(), ViewBorder);
                ShouldCenterAtMouseOnShow = false;
            }
            else if (ShouldCenterOnScreenOnShow) // 首次唤起且强制居中屏幕
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                var wa = SystemParameters.WorkArea;
                // 首次此时尚未渲染，用 Width/Height 计算
                this.Left = wa.Left + (wa.Width - this.Width) / 2;
                this.Top = wa.Top + (wa.Height - this.Height) / 2;
                ShouldCenterOnScreenOnShow = false;
            }
        }

        #endregion

        #region 窗口定位辅助

        /// <summary>
        /// 计算 FunctionBarGrid 中心点距窗口顶部的距离（DIP），用于让功能栏对齐鼠标。
        /// </summary>
        internal double GetFunctionBarCenterOffsetFromTop()
        {
            // 布局已完成
            try
            {
                if (FunctionBarGrid != null && FunctionBarGrid.ActualHeight > 0)
                {
                    Point p = FunctionBarGrid.TranslatePoint(new Point(0, 0), this);
                    return p.Y + FunctionBarGrid.ActualHeight / 2.0;
                }
            }
            catch { }

            // 布局未就绪
            double buttonSize = (DataContext as MainWindowViewModel)?.ButtonSize ?? 60;
            double buttonGap = (DataContext as MainWindowViewModel)?.ButtonGap ?? 10;
            if (buttonSize <= 0) buttonSize = 60;
            if (buttonGap <= 0) buttonGap = 10;

            const double titleBarHeight = 31.0;
            const double functionBarHeight = 25.5;

            double globalGridHeight = 3 * (buttonSize + buttonGap);
            double commonGridHeight = 4 * (buttonSize + buttonGap);
            double gridHeight = titleBarHeight + globalGridHeight + functionBarHeight + commonGridHeight;

            double windowHeight = (ActualHeight > 0) ? ActualHeight
                                : (!double.IsNaN(Height) && Height > 0 ? Height : 850);
            double topInset = Math.Max(0, (windowHeight - gridHeight) / 2.0);

            return topInset + titleBarHeight + globalGridHeight + functionBarHeight / 2.0;
        }

        #endregion

        #region 状态监听与UI刷新

        /// <summary>
        /// 判断屏幕坐标是否在 MainWindow 或其关联菜单的可见区域内。
        /// </summary>
        public bool IsPointInsideMainWindowOrMenus(int screenX, int screenY)
        {
            var vb = ViewBorder;
            if (vb != null && vb.IsVisible && vb.ActualWidth > 0 && vb.ActualHeight > 0)
            {
                var tl = vb.PointToScreen(new System.Windows.Point(0, 0));
                var br = vb.PointToScreen(new System.Windows.Point(vb.ActualWidth, vb.ActualHeight));
                if (screenX >= tl.X && screenX <= br.X && screenY >= tl.Y && screenY <= br.Y)
                    return true;
            }

            if (buttonManager != null && buttonManager.isClosing) return true;
            return false;
        }

        private void SubscribeStateEvents()
        {
            AppStateManager.AppearanceChanged += OnAppearanceChanged;
            AppStateManager.ConventionsChanged += OnConventionsChanged;
            AppStateManager.ActionPageChanged += OnActionPageChanged;
            AppStateManager.SceneListChanged += OnSceneListChanged;
            AppStateManager.LockStateChanged += OnLockStateChanged;
            AppStateManager.IsDarkModeChanged += OnIsDarkModeChanged;
        }

        private void UnsubscribeStateEvents()
        {
            AppStateManager.AppearanceChanged -= OnAppearanceChanged;
            AppStateManager.ConventionsChanged -= OnConventionsChanged;
            AppStateManager.ActionPageChanged -= OnActionPageChanged;
            AppStateManager.SceneListChanged -= OnSceneListChanged;
            AppStateManager.LockStateChanged -= OnLockStateChanged;
            AppStateManager.IsDarkModeChanged -= OnIsDarkModeChanged;
        }

        private void OnAppearanceChanged(Shortpad.Models.Settings.Appearance? appearance)
        {
            Interlocked.Exchange(ref _latestAppearance, appearance);
            MarkDirty("appearance");
            ScheduleRefresh();
        }
        private void OnConventionsChanged()
        {
            MarkDirty("conventions");
            ScheduleRefresh();
        }
        private void OnActionPageChanged(string table)
        {
            if (_isSelfTriggered && Dispatcher.CheckAccess()) return;
            MarkDirty($"page:{table}");
            ScheduleRefresh();
        }

        private void OnIsDarkModeChanged(bool isDark)
        {
            MarkDirty("appearance");
            ScheduleRefresh();
        }

        private void OnSceneListChanged(string table)
        {
            MarkDirty($"scenes:{table}");
            ScheduleRefresh();
        }
        private void OnLockStateChanged() { MarkDirty("lock"); ScheduleRefresh(); }

        private void NotifyActionPageChanged(string table)
        {
            _isSelfTriggered = true;
            try { AppStateManager.NotifyActionPageChanged(table); }
            finally { _isSelfTriggered = false; }
        }

        private void MarkDirty(string key)
        {
            lock (_dirtyLock) { _dirty.Add(key); }
        }

        private bool ConsumeDirty(string key)
        {
            lock (_dirtyLock) { return _dirty.Remove(key); }
        }

        private List<string> ConsumeDirtyByPrefix(string prefix)
        {
            lock (_dirtyLock)
            {
                var keys = _dirty
                    .Where(k => k.StartsWith(prefix, StringComparison.Ordinal))
                    .ToList();

                foreach (var k in keys)
                    _dirty.Remove(k);

                // 返回去掉前缀后的表名
                return keys.Select(k => k.Substring(prefix.Length)).ToList();
            }
        }

        private void ScheduleRefresh()
        {
            // 事件可能来自后台线程，先切回 UI 线程
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(ScheduleRefresh));
                return;
            }

            // 同一波通知合并成一次刷新
            if (_refreshScheduled) return;
            _refreshScheduled = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _refreshScheduled = false;

                if (!isInitialized) return; // 首次可见前不刷
                RefreshOnShow(AppStateManager.CommonState ?? DEFAULT_STYLE);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        /// <summary>
        /// 按脏位增量刷新 UI（在 UI 线程调用）
        /// </summary>
        private void RefreshOnShow(string commonState)
        {
            if (_isShutdown || ViewModel is not { } vm || vm.Global.CurrentPage is null) return;

            if (ConsumeDirty("lock")) vm.IsLocked = AppStateManager.Locked;

            if (ConsumeDirty("appearance"))
            {
                var theme = AppStateManager.IsDarkMode ? "Dark" : "Light";
                var appearance = Interlocked.Exchange(ref _latestAppearance, null);
                if (appearance?.ThemeName == theme) vm.ApplyAppearance(appearance);
                else vm.ReloadAppearance(AppStateManager.IsDarkMode);

                buttonManager.InvalidateAppearance();
                try { iconManager.SetImageWithGifSupport(BackgroundImage, vm.BackgroundImagePath); } catch { }
                RefreshPageButtonColors(GlobalButtonPanel, vm.Global.PageIndex);
                RefreshPageButtonColors(CommonButtonPanel, vm.Common.PageIndex);
            }

            if (ConsumeDirty("conventions"))
            {
                vm.ReloadConventions();
                buttonManager.ReloadConventions();
            }

            var pages = ConsumeDirtyByPrefix("page:");
            var scenes = ConsumeDirtyByPrefix("scenes:");
            RefreshRegion(vm.Global, pages, scenes);
            if (vm.TrySwitchCommonScene(commonState))
                RenderRegion(vm.Common, rebuild: true);
            else
                RefreshRegion(vm.Common, pages, scenes);
        }

        private void RefreshRegion(ActionRegionViewModel region, List<string> pages, List<string> scenes)
        {
            bool countChanged = scenes.Contains(region.Table);
            if (!countChanged && !pages.Contains(region.Table)) return;
            region.RefreshPages(countChanged);
            RenderRegion(region, rebuild: true);
        }

        private void RefreshPageButtonColors(Panel panel, int selectedIndex)
        {
            var selected = SelectedBrush;
            var unselected = UnSelectedBrush;
            foreach (Button button in panel.Children.OfType<Button>())
                button.Background = button.Tag is int index && index == selectedIndex ? selected : unselected;
        }

        #endregion

        #region 页面与按钮生成

        private void RenderRegion(ActionRegionViewModel region, bool rebuild = false)
        {
            if (region.CurrentPage is not { } page) return;
            var parent = region.IsGlobal ? GlobalGrid : CommonGrid;
            var panel = region.IsGlobal ? GlobalButtonPanel : CommonButtonPanel;

            if (rebuild)
            {
                parent.Children.Clear();
                GeneratePageButtons(region, panel);
            }

            Grid? target = null;
            foreach (var grid in parent.Children.OfType<Grid>())
            {
                bool isCurrent = ReferenceEquals(grid.Tag, page);
                grid.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;
                if (isCurrent) target = grid;
            }

            if (target == null) parent.Children.Add(GeneratePageGrid(region, page));
            RefreshPageButtonColors(panel, region.PageIndex);

            if (!region.IsGlobal)
            {
                CommonTextBlock.Text = page.Title;
                CommonTextBlock.ToolTip = page.Title;
            }
        }

        private void GeneratePageButtons(ActionRegionViewModel region, Panel panel)
        {
            panel.Children.Clear();
            if (region.PageCount <= 1) return;

            var style = (Style)FindResource("ActionPageChangeButton");
            for (int i = 0; i < region.PageCount; i++)
            {
                var button = new Button { Style = style, Tag = i };
                button.Click += region.IsGlobal ? GlobalPageChangeButton_Click : CommonPageChangeButton_Click;
                panel.Children.Add(button);
            }
        }

        private void GlobalPageChangeButton_Click(object sender, RoutedEventArgs e) => SelectPage(sender, ViewModel?.Global);
        private void CommonPageChangeButton_Click(object sender, RoutedEventArgs e) => SelectPage(sender, ViewModel?.Common);

        private void SelectPage(object sender, ActionRegionViewModel? region)
        {
            if (sender is Button { Tag: int index } && region?.SelectPage(index) == true)
                RenderRegion(region);
        }

        private void GlobalGrid_MouseWheel(object sender, MouseWheelEventArgs e) => MovePage(e.Delta, ViewModel?.Global);
        private void CommonGrid_MouseWheel(object sender, MouseWheelEventArgs e) => MovePage(e.Delta, ViewModel?.Common);

        private void MovePage(int wheelDelta, ActionRegionViewModel? region)
        {
            if (region != null && ViewModel?.MovePage(region, -Math.Sign(wheelDelta)) == true)
                RenderRegion(region);
        }

        private Grid GeneratePageGrid(ActionRegionViewModel region, ActionPageSnapshot page)
        {
            var grid = new Grid { Tag = page };
            AddGridRows(grid, region.Rows);
            AddGridColumns(grid, ActionRegionViewModel.Columns);
            AddButtonsToGrid(grid, page);
            return grid;
        }

        /// <summary>
        /// 为Grid添加行定义（含间隔）
        /// </summary>
        /// <param name="grid">目标Grid</param>
        /// <param name="rows">行数</param>
        private void AddGridRows(Grid grid, int rows)
        {
            var converter = new DoubleToGridLengthConverter();
            for (int i = 0; i < rows * 2 - 1; i++)
            {
                var rowDef = new RowDefinition();
                if (i % 2 != 0)
                {
                    var binding = new Binding("ButtonGap")
                    {
                        Source = this.DataContext,
                        Converter = converter
                    };
                    rowDef.SetBinding(RowDefinition.HeightProperty, binding);
                }
                else
                {
                    rowDef.Height = new GridLength(1, GridUnitType.Auto);
                }
                grid.RowDefinitions.Add(rowDef);
            }
        }

        /// <summary>
        /// 为Grid添加列定义（含间隔）
        /// </summary>
        /// <param name="grid">目标Grid</param>
        /// <param name="cols">列数</param>
        private void AddGridColumns(Grid grid, int cols)
        {
            var converter = new DoubleToGridLengthConverter();
            for (int j = 0; j < cols * 2 - 1; j++)
            {
                var colDef = new ColumnDefinition();
                if (j % 2 != 0)
                {
                    var binding = new Binding("ButtonGap")
                    {
                        Source = this.DataContext,
                        Converter = converter
                    };
                    colDef.SetBinding(ColumnDefinition.WidthProperty, binding);
                }
                else
                {
                    colDef.Width = new GridLength(1, GridUnitType.Auto);
                }
                grid.ColumnDefinitions.Add(colDef);
            }
        }

        private void AddButtonsToGrid(Grid grid, ActionPageSnapshot page)
        {
            var style = (Style)FindResource("Button");
            foreach (var slot in page.Slots)
            {
                var button = CreateButton(ControlNameHelper.GetButtonName(slot.ButtonId), style);
                SlotByButton.Add(button, slot);
                Grid.SetRow(button, slot.Row * 2);
                Grid.SetColumn(button, slot.Column * 2);
                BindButtonEvents(button);
                buttonManager.RefreshButtonDisplay(button, slot.Data, ViewModel!.ButtonSize);
                grid.Children.Add(button);
            }
        }

        /// <summary>
        /// 创建一个按钮并设置基本属性
        /// </summary>
        /// <param name="name">按钮名称</param>
        /// <param name="style">按钮样式</param>
        private Button CreateButton(string name, Style style)
        {
            var btn = new Button { Name = name, Style = style };

            // 使用完整的命名空间
            var widthBinding = new Binding("ButtonSize") { Source = this.DataContext };
            var heightBinding = new Binding("ButtonSize") { Source = this.DataContext };

            btn.SetBinding(FrameworkElement.WidthProperty, widthBinding);
            btn.SetBinding(FrameworkElement.HeightProperty, heightBinding);

            return btn;
        }

        #endregion

        #region UI 事件处理

        // 加载数据库和Button
        private void MainWindow_Loaded(object sender, RoutedEventArgs e) => SetMainWindowState();

        /// <summary>
        /// 静默隐藏
        /// </summary>
        public void HideWindowSilently()
        {
            if (_isShutdown || _isSilentlyHidden) return;

            _isSilentlyHidden = true;
            Opacity = 0;
            IsHitTestVisible = false;
            HandleAutoReturn(); // 处理自动返回

            try
            {
                var controller = WpfAnimatedGif.ImageBehavior.GetAnimationController(BackgroundImage);
                controller?.Pause();
            }
            catch { }
        }

        /// <summary>
        /// 静默显示
        /// </summary>
        public void ShowWindowSilently()
        {
            if (_isShutdown) return;
            bool firstShow = !IsVisible;
            if (firstShow)
            {
                Opacity = 0;
                Show();
            }

            _isSilentlyHidden = false;

            RefreshOnShow(AppStateManager.CommonState ?? DEFAULT_STYLE);

            Opacity = 1;
            IsHitTestVisible = true;

            try
            {
                var controller = WpfAnimatedGif.ImageBehavior.GetAnimationController(BackgroundImage);
                controller?.Play();
            }
            catch { }
        }

        // 添加关闭标志防止报错
        private void MainWindow_Closing(object sender, EventArgs e) => buttonManager.isClosing = true;

        // 左键点击按钮时执行动作
        private async void DoAction(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button; // 获取Button对象
            string buttonType = GetButtonType(sender); // 获取按钮类型
            if (button.Tag is ButtonData data)
            {
                if (!AppStateManager.MainWindowPinned && data.ActionType != ActionType.OpenActionPage)
                    HideWindowSilently();

                if (HandleShiftKeyAction(button, buttonType)) return; // 处理Shift键动作
                using (var actionManager = new ActionManager())
                {
                    await actionManager.DoActionAsync(data, buttonType);
                }
            }
            else
            {
                HandleEmptyButtonClick(sender, buttonType); // 处理空按钮点击
            }
        }

        /// <summary>
        /// 处理Shift键动作
        /// </summary>
        /// <param name="button">按钮对象</param>
        /// <param name="buttonType">按钮类型</param>
        private bool HandleShiftKeyAction(Button button, string buttonType)
        {
            if (Keyboard.IsKeyDown(Key.LeftShift))
            {
                int buttonId = ControlNameHelper.ParseButtonId(button);
                AddActionWindow addWindow = new(buttonId, buttonType, 0); // 创建添加窗口
                addWindow.Show(); // 显示添加窗口
                return true; // 处理Shift键动作
            }
            return false; // 未处理Shift键动作
        }

        /// <summary>
        /// 处理自动返回第一页
        /// </summary>
        private void HandleAutoReturn()
        {
            if (ViewModel is not { } vm) return;
            if (vm.Global.ReturnToFirstPageOnHide()) RenderRegion(vm.Global);
            if (vm.Common.ReturnToFirstPageOnHide()) RenderRegion(vm.Common);
        }

        /// <summary>
        /// 处理空按钮点击
        /// </summary>
        /// <param name="sender">发送者</param>
        /// <param name="buttonType">按钮类型</param>
        private void HandleEmptyButtonClick(object sender, string buttonType)
        {
            if (ViewModel?.ShowAddImage == true)
                buttonManager.OpenMenu(sender, "CreatActionMenu", this, buttonType);
        }

        // 右键按钮打开菜单
        public void OpenCreatActionMenu(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Button button) return;
            string buttonType = GetButtonType(button);

            // 检查动作是否为扩展类型
            if (button.Tag is ButtonData buttonData && buttonData.ActionType == ActionType.LoadExtension)
            {
                if (buttonManager.CheckExtensionHasContextMenu(button))  // 扩展是否支持右键菜单
                {
                    buttonManager.TryLoadExtensionContextMenu(button, buttonType, this);  // 尝试加载扩展菜单
                    return;
                }
            }

            string menuType = button.Tag is ButtonData ? "OperationMenu" : "CreatActionMenu";
            buttonManager.OpenMenu(button, menuType, this, buttonType);  // 使用默认菜单
        }

        // 允许拖拽
        private void Button_PreviewDragOver(object sender, DragEventArgs e) => buttonManager.Button_PreviewDragOver(sender, e);

        /// <summary>
        /// 处理文件拖拽到按钮上
        /// </summary>
        public void Button_Drop(object sender, DragEventArgs e)
        {
            if (sender is Button button && ViewModel is { } vm && SlotByButton.TryGetValue(button, out var slot))
            {
                double buttonSize = vm.ButtonSize;
                double titleMaxWidth = buttonManager.GetTitleMaxWidthForButtonSize(buttonSize);
                buttonManager.Button_Drop(button, e, buttonSize, titleMaxWidth, slot.Table);
                UpdateButtonContent(slot.ButtonId, slot.Table);
            }
        }

        // 鼠标左键按下时记录初始位置
        public void Button_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is Button button)
                buttonManager.Button_PreviewMouseLeftButtonDown(sender, e); // 记录初始位置
        }

        // 鼠标移动时检查是否满足拖拽条件
        public void Button_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (sender is Button button && e.LeftButton == MouseButtonState.Pressed)
                buttonManager.Button_PreviewMouseMove(sender, e, true, GetButtonType(sender)); // 检查拖拽条件
        }

        // 鼠标左键释放时重置状态
        private void Button_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => buttonManager.Button_PreviewMouseLeftButtonUp(sender, e);

        // 打开标题菜单
        private void OpenTitleMenu(object sender, RoutedEventArgs e) => TitlePop.IsOpen = true; // 打开菜单

        // 退出Shortpad
        private void QuitShortpad(object sender, RoutedEventArgs e)
        {
            TitlePop.IsOpen = false; // 关闭菜单
            (System.Windows.Application.Current as App)?.Shutdown(); // 通过App类正确关闭应用，确保OnExit方法被调用
        }

        // 打开动作管理窗口
        private void OpenActionPageManageWindow(object sender, RoutedEventArgs e)
        {
            TitlePop.IsOpen = false;
            WindowHelper.OpenTargetWindow("ActionPageManageWindow");
        }

        /// <summary>
        /// 绑定按钮事件
        /// </summary>
        /// <param name="button">指定绑定的 Button</param>
        private void BindButtonEvents(Button button)
        {
            button.Click += DoAction; // 左键点击
            button.Drop += Button_Drop; // 拖拽
            button.PreviewDragOver += Button_PreviewDragOver; // 添加拖拽
            button.MouseRightButtonDown += OpenCreatActionMenu; // 右键点击
            button.PreviewMouseMove += Button_PreviewMouseMove; // 鼠标移动
            button.PreviewMouseLeftButtonUp += Button_PreviewMouseLeftButtonUp; // 鼠标左键释放
            button.PreviewMouseLeftButtonDown += Button_PreviewMouseLeftButtonDown; // 鼠标左键按下
            button.MouseEnter += Button_MouseEnter; // 鼠标移入
            button.MouseLeave += Button_MouseLeave; // 鼠标移出
        }

        // 锁定通用动作页
        private void LockCommonActionPage(object sender, RoutedEventArgs e)
        {
            AppStateManager.Locked = !AppStateManager.Locked; // 切换锁定状态
            ((MainWindowViewModel)this.DataContext).IsLocked = AppStateManager.Locked; // 更新数据绑定
        }

        // 点击标签打开动作页管理窗口
        private void CommonTextBlock_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            WindowHelper.OpenTargetWindow("ActionPageManageWindow", CommonStyle);
        }

        // 右键锁定 Button 切换菜单
        private void OpenSelectActionPageMenu(object sender, MouseButtonEventArgs e) => buttonManager.OpenMenu(sender, "SelectActionPageMenu", this, GetButtonType(sender)); // 打开菜单

        /// <summary>
        /// 获取按钮类型
        /// </summary>
        /// <param name="sender"> 按钮对象 </param>
        private string GetButtonType(object sender) =>
            sender is Button button && SlotByButton.TryGetValue(button, out var slot) ? slot.Table : CommonStyle;

        /// <summary>
        /// 更新按钮内容
        /// </summary>
        /// <param name="buttonID"> 按钮ID </param>
        /// <param name="tableName"> 数据库表名 </param>
        public void UpdateButtonContent(int buttonID, string tableName)
        {
            if (ViewModel is not { } vm) return;
            var region = tableName == GLOBAL_STYLE ? vm.Global : vm.Common;
            if (region.Table == tableName && region.RefreshSlot(buttonID) is { } slot)
            {
                var parent = region.IsGlobal ? GlobalGrid : CommonGrid;
                var button = parent.Children.OfType<Grid>()
                    .Where(grid => grid.Tag is ActionPageSnapshot page && page.Index == buttonID / 100)
                    .SelectMany(grid => grid.Children.OfType<Button>())
                    .FirstOrDefault(item => SlotByButton.TryGetValue(item, out var mapped) && ReferenceEquals(mapped, slot));
                if (button != null) buttonManager.RefreshButtonDisplay(button, slot.Data, vm.ButtonSize);
            }
            NotifyActionPageChanged(tableName);
        }

        // 拖拽动作按钮到上面删除动作
        private void CloseMainWindowButton_Drop(object sender, DragEventArgs e)
        {
            string commonStyle = CommonStyle;
            buttonManager.DeleteActionByDrag(this, commonStyle);
            NotifyActionPageChanged(commonStyle);
        }

        /// <summary>
        /// 鼠标左键拖动窗口
        /// </summary>
        private void MoveMainWindow(object sender, EventArgs e) => DragMove(); // 触发窗口拖动

        /// <summary>
        /// 打开设置窗口
        /// </summary>
        private void OpenSettingWindow(object sender, RoutedEventArgs e) => WindowHelper.OpenTargetWindow("SettingWindow"); // 打开设置窗口

        /// <summary>
        /// 订住功能面板
        /// </summary>
        private void PinShortpad(object sender, EventArgs e)
        {
            AppStateManager.MainWindowPinned = !AppStateManager.MainWindowPinned; // 反转 AppStateManager.Pinned
            ((MainWindowViewModel)this.DataContext).IsPinned = AppStateManager.MainWindowPinned; // 反转 ViewModel 的 IsPinned
        }

        /// <summary>
        /// 关闭功能面板
        /// </summary>
        private void HideMainWindow(object sender, EventArgs e) => HideWindowSilently(); // 隐藏窗口

        /// <summary>
        /// 切换动作页（根据按钮数据，切换到指定类型和索引的动作页）
        /// </summary>
        public void OpenActionPage(ButtonData data)
        {
            if (ViewModel is not { } vm || !int.TryParse(data.Data2, out int index)) return;
            if (!vm.OpenActionPage(data.Data1, index)) return;

            bool isGlobal = data.Data1 == GLOBAL_STYLE;
            RenderRegion(isGlobal ? vm.Global : vm.Common, rebuild: !isGlobal);
        }

        // 点击按钮打开搜索窗口
        private void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            SearchWindow searchWindow = System.Windows.Application.Current.Windows.OfType<SearchWindow>().FirstOrDefault(); // 获取搜索窗口
            if (searchWindow == null)
            {
                searchWindow = new SearchWindow(); // 创建搜索窗口
                searchWindow.Show(); // 显示窗口
                if (!AppStateManager.MainWindowPinned)
                    HideWindowSilently();
            }
            else
            {
                searchWindow.Close(); // 关闭窗口
            }
        }

        #endregion

        #region 样式与动画特效

        /// <summary>
        /// 鼠标移入按钮时的处理：
        /// 1. 有Tag（有数据）的按钮执行放大动画（如允许）。
        /// 2. 无Tag（空按钮）显示添加图片（如允许）。
        /// </summary>
        private void Button_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is Button btn && DataContext is MainWindowViewModel vm)
            {
                if (btn.Tag != null) // 有数据的按钮，执行放大动画
                {
                    if (vm.ShowActionButtonMouseOver)
                    {
                        AnimateButtonScale(btn);
                    }
                }
                else // 空按钮，显示添加图片
                {
                    if (vm.ShowAddImage)
                    {
                        ShowAddImageOnButton(btn, vm.ButtonSize);
                    }
                }
            }
        }

        /// <summary>
        /// 动画按钮缩放
        /// </summary>
        private void AnimateButtonScale(Button btn)
        {
            var border = VisualHelper.FindVisualChild<Border>(btn);
            if (border == null) return;

            var scale = new ScaleTransform(1, 1);
            border.RenderTransformOrigin = new Point(0.5, 0.5);
            border.RenderTransform = scale;

            var animX = new DoubleAnimation(1.05, TimeSpan.FromMilliseconds(100));
            var animY = new DoubleAnimation(1.05, TimeSpan.FromMilliseconds(100));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, animX);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animY);
        }

        /// <summary>
        /// 在按钮上显示添加图片
        /// </summary>
        private void ShowAddImageOnButton(Button btn, double buttonSize)
        {
            double imageSize = buttonSize / 2.0;
            btn.Content = new Image
            {
                Source = new BitmapImage(new Uri("pack://application:,,,/Resources/Images/Buttons/button_add.png")),
                Stretch = Stretch.Uniform,
                Height = imageSize,
                Width = imageSize,
                Opacity = 0.5
            };
        }

        /// <summary>
        /// 鼠标移出按钮时的处理：
        /// 1. 有Tag（有数据）的按钮还原缩放动画。
        /// 2. 无Tag（空按钮）移除添加图片。
        /// </summary>
        private void Button_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender is Button btn)
            {
                if (btn.Tag != null) // 有数据的按钮，还原缩放动画
                {
                    RestoreButtonScale(btn);
                }
                else // 空按钮，移除图片
                {
                    btn.Content = null;
                }
            }
        }

        /// <summary>
        /// 还原有Tag按钮的缩放动画。
        /// </summary>
        /// <param name="btn">目标按钮</param>
        private void RestoreButtonScale(Button btn)
        {
            var border = VisualHelper.FindVisualChild<Border>(btn); // 获取按钮边框
            if (border != null)
            {
                var scale = border.RenderTransform as ScaleTransform; // 获取缩放动画
                if (scale != null)
                {
                    var animX = new DoubleAnimation(1, TimeSpan.FromMilliseconds(100)); // 缩放动画
                    var animY = new DoubleAnimation(1, TimeSpan.FromMilliseconds(100));
                    scale.BeginAnimation(ScaleTransform.ScaleXProperty, animX); // 开始动画
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty, animY);
                }
            }
        }

        #endregion

        #region 资源释放与生命周期

        protected override void OnClosed(EventArgs e)
        {
            ShutdownResources();
            base.OnClosed(e);
        }

        /// <summary>
        /// 资源释放
        /// </summary>
        public void ShutdownResources()
        {
            if (_isShutdown) return;
            _isShutdown = true;

            UnsubscribeStateEvents();

            try { cancellationTokenSource.Cancel(); } catch { }
            try { cancellationTokenSource.Dispose(); } catch { }

            CleanUpResources();

            Task.Run(() =>
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized);
            });
        }

        /// <summary>
        /// 清理指定Grid中的所有Grid及其子元素
        /// </summary>
        /// <param name="grid">要清理的Grid</param>
        private void CleanUpGrid(Grid grid)
        {
            foreach (Grid Grid in VisualHelper.FindVisualChildren<Grid>(grid))
            {
                foreach (Button button in VisualHelper.FindVisualChildren<Button>(Grid))
                {
                    // 移除所有事件处理器
                    button.Click -= DoAction; // 左键点击
                    button.Drop -= Button_Drop; // 拖拽
                    button.PreviewDragOver -= Button_PreviewDragOver; // 添加拖拽
                    button.MouseRightButtonDown -= OpenCreatActionMenu; // 右键点击
                    button.PreviewMouseMove -= Button_PreviewMouseMove; // 鼠标移动
                    button.PreviewMouseLeftButtonUp -= Button_PreviewMouseLeftButtonUp; // 鼠标左键释放
                    button.PreviewMouseLeftButtonDown -= Button_PreviewMouseLeftButtonDown; // 鼠标左键按下
                    button.MouseEnter -= Button_MouseEnter; // 鼠标移入
                    button.MouseLeave -= Button_MouseLeave; // 鼠标移出

                    // 清理按钮内容和资源
                    button.Content = null; // 清理按钮内容
                    button.Tag = null; // 清理按钮标签
                    button.Background = null; // 清理按钮背景
                }
                Grid.Children.Clear();
            }
            grid.Children.Clear();
        }

        // 清理所有动态添加的事件处理器
        private void CleanUpEventHandlers()
        {
            foreach (Button button in GlobalButtonPanel.Children.OfType<Button>()) // 清理全局按钮面板事件
            {
                button.Click -= GlobalPageChangeButton_Click; // 全局页面切换按钮点击
            }

            foreach (Button button in CommonButtonPanel.Children.OfType<Button>()) // 清理公共按钮面板事件
            {
                button.Click -= CommonPageChangeButton_Click; // 通用页面切换按钮点击
            }
        }

        /// <summary>
        /// 清理窗口资源（在窗口变为不可见时调用）
        /// </summary>
        private void CleanUpResources()
        {
            CleanUpEventHandlers(); // 清理事件处理器
            CleanUpGrid(GlobalGrid); // 清理全局网格
            CleanUpGrid(CommonGrid); // 清理通用网格

            // 清理背景图片
            if (BackgroundImage != null)
            {
                BackgroundImage.Source = null;
            }

            // 清理 DataContext
            this.DataContext = null;
        }

        #endregion
    }
}