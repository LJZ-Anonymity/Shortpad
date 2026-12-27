using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MessageBox = System.Windows.MessageBox;
using DragDropEffects = System.Windows.DragDropEffects;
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
using Shortpad.UI.Media;
using Shortpad.Plugins.Marketplace;
using Shortpad.Services.Updates;
using Shortpad.Windows.ToolWindows;
using System.ComponentModel;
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
        private readonly Dictionary<ActionSlotViewModel, Button> _buttonsBySlot = new();
        public readonly ButtonManager buttonManager = new();
        private readonly IconManager iconManager = new();
        private readonly HashSet<string> _dirty = new();
        private readonly object _dirtyLock = new();
        private bool isInitialized = false; // 初始化标志
        private bool _isShutdown = false; // 资源是否已释放
        private bool _isSilentlyHidden;
        private bool _refreshScheduled; // 刷新调度中
        private bool _isSelfTriggered; // 自身触发标志
        private PluginMarketPreviewWindow? _pluginMarketPreview;
        private bool _addingMarketPlugin;
        private string CommonStyle => ViewModel?.Common.Table ?? DEFAULT_STYLE;

        public MainWindow()
        {
            InitializeComponent();
            UpdateService.Current.PropertyChanged += UpdateStateChanged;
            RefreshUpdateIndicator();
            LayoutUpdated += PanelLayoutUpdated;
            _imageSourceDescriptor = DependencyPropertyDescriptor.FromProperty(
                System.Windows.Controls.Image.SourceProperty, typeof(System.Windows.Controls.Image));
            _imageOpacityDescriptor = DependencyPropertyDescriptor.FromProperty(
                OpacityProperty, typeof(System.Windows.Controls.Image));
            _imageSourceDescriptor?.AddValueChanged(BackgroundImage, PanelImageChanged);
            _imageOpacityDescriptor?.AddValueChanged(BackgroundImage, PanelImageChanged);
        }

        private void UpdateStateChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(() => UpdateStateChanged(sender, e));
                return;
            }
            if (e.PropertyName == nameof(UpdateService.HasUpdate)) RefreshUpdateIndicator();
        }

        private void RefreshUpdateIndicator()
        {
            var visibility = UpdateService.Current.HasUpdate ? Visibility.Visible : Visibility.Collapsed;
            UpdateTip.Visibility = visibility;
            UpdateMenuItem.Visibility = visibility;
        }

        private void ShowUpdateHistory(object sender, RoutedEventArgs e)
        {
            TitlePop.IsOpen = false;
            new UpdateHistoryWindow { WindowStartupLocation = WindowStartupLocation.CenterScreen }.Show();
        }

        private readonly DependencyPropertyDescriptor? _imageSourceDescriptor;
        private readonly DependencyPropertyDescriptor? _imageOpacityDescriptor;

        // LayoutUpdated also fires for unrelated descendants. These three visuals are
        // siblings in MainGrid, so their local offsets, sizes and transforms are
        // sufficient to detect changes before computing the relative transforms.
        internal readonly record struct VisualLayout(DependencyObject? Parent, Vector Offset, Size Size, Matrix Transform)
        {
            internal static VisualLayout Capture(Visual visual, Size size) => new(
                VisualTreeHelper.GetParent(visual), VisualTreeHelper.GetOffset(visual), size,
                VisualTreeHelper.GetTransform(visual)?.Value ?? Matrix.Identity);
        }

        private readonly record struct PanelLayoutState(ImageSource Source, double Opacity, double ButtonSize,
            string GlobalTable, int GlobalRows, int GlobalPages, string CommonTable, int CommonRows, int CommonPages,
            VisualLayout Image, VisualLayout Global, VisualLayout Common);

        private PanelLayoutState? _lastPanelLayout;
        private PanelImageFileVersion? _backgroundFileVersion;

        private void PanelImageChanged(object? sender, EventArgs e) => UpdatePanelBackground();
        private void PanelLayoutUpdated(object? sender, EventArgs e) => UpdatePanelBackground();

        private void UpdatePanelBackground()
        {
            if (_isShutdown || BackgroundImage.Source == null ||
                BackgroundImage.ActualWidth <= 0 || BackgroundImage.ActualHeight <= 0 ||
                ViewModel is not { } vm)
            {
                _lastPanelLayout = null;
                PanelBackground.Current.Publish(null);
                return;
            }
            try
            {
                var layout = new PanelLayoutState(BackgroundImage.Source, BackgroundImage.Opacity, vm.ButtonSize,
                    vm.Global.Table, vm.Global.Rows, vm.Global.PageCount, vm.Common.Table, vm.Common.Rows, vm.Common.PageCount,
                    VisualLayout.Capture(BackgroundImage, BackgroundImage.RenderSize),
                    VisualLayout.Capture(GlobalGrid, GlobalGrid.RenderSize),
                    VisualLayout.Capture(CommonGrid, CommonGrid.RenderSize));
                if (_lastPanelLayout == layout) return;

                Rect Bounds(FrameworkElement element) => element.TransformToVisual(BackgroundImage)
                    .TransformBounds(new Rect(element.RenderSize));
                var snapshot = new PanelBackgroundSnapshot(BackgroundImage.Source, BackgroundImage.Opacity,
                    new Rect(BackgroundImage.RenderSize), vm.ButtonSize,
                    new PanelRegion(vm.Global.Table, vm.Global.Rows, vm.Global.PageCount, Bounds(GlobalGrid)),
                    new PanelRegion(vm.Common.Table, vm.Common.Rows, vm.Common.PageCount, Bounds(CommonGrid)));
                _lastPanelLayout = layout;
                PanelBackground.Current.Publish(snapshot);
            }
            catch (InvalidOperationException)
            {
                // The visual may be detached while the window is closing.
                _lastPanelLayout = null;
                PanelBackground.Current.Publish(null);
            }
        }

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
            ApplyPanelBackground(vm.BackgroundImagePath);
            InitializePageGrids(vm);
        }

        public async Task InitializeAsync()
        {
            if (isInitialized || _isShutdown) return;
            isInitialized = true;

            var vm = CreateViewModel();
            string style = vm.ResolveCommonTable(AppStateManager.CommonState);
            string backgroundPath = vm.BackgroundImagePath;
            var backgroundVersion = PanelImageFileVersion.Read(backgroundPath);
            var bgTask = iconManager.LoadBackgroundAsync(backgroundPath);
            await Task.WhenAll(ButtonManager.PrewarmAsync(style, vm.ButtonSize), bgTask);
            if (_isShutdown) return;

            iconManager.ApplyBackground(BackgroundImage, await bgTask, backgroundPath);
            _backgroundFileVersion = backgroundVersion;
            if (_isSilentlyHidden) PanelAnimationPlayback.SetPlaying(BackgroundImage, false);
            InitializePageGrids(vm, style);
        }

        private void ApplyPanelBackground(string path)
        {
            var version = PanelImageFileVersion.Read(path);
            if (version.HasValue && _backgroundFileVersion == version) return;
            try
            {
                iconManager.SetImageWithGifSupport(BackgroundImage, path, reload: true);
                _backgroundFileVersion = version;
                if (_isSilentlyHidden) PanelAnimationPlayback.SetPlaying(BackgroundImage, false);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Panel background: {ex.Message}"); }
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
            SetPanelAnimationsPlaying(false);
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
            RenderRegion(vm.Common);
        }

        private void InitializePageGrids(MainWindowViewModel vm, string? commonStyle = null)
        {
            vm.Global.OpenScene(GLOBAL_STYLE);
            vm.Common.OpenScene(commonStyle ?? vm.ResolveCommonTable(AppStateManager.CommonState));
            RenderRegion(vm.Global);
            RenderRegion(vm.Common);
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

                // Dirty flags remain pending until ShowWindowSilently refreshes the panel.
                if (_isShutdown || !isInitialized || IsHiddenOrInvisible) return;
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
                ApplyPanelBackground(vm.BackgroundImagePath);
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
                RenderRegion(vm.Common);
            else
                RefreshRegion(vm.Common, pages, scenes);
        }

        private void RefreshRegion(ActionRegionViewModel region, List<string> pages, List<string> scenes)
        {
            bool countChanged = scenes.Contains(region.Table);
            if (!countChanged && !pages.Contains(region.Table)) return;
            region.RefreshPages(countChanged);
            RenderRegion(region);
        }
        #endregion

        #region 页面与按钮生成

        /// <summary>
        /// 刷新区域。格位内容由 ItemsControl 绑定产生，这里只负责切换当前页并同步圆点配色。
        /// </summary>
        private void RenderRegion(ActionRegionViewModel region)
        {
            if (region.CurrentPage is not { } page) return;
            if (!region.IsGlobal)
            {
                CommonTextBlock.Text = page.Title;
                CommonTextBlock.ToolTip = page.Title;
            }
        }

        private void GlobalGrid_MouseWheel(object sender, MouseWheelEventArgs e) => MovePage(e.Delta, ViewModel?.Global);
        private void CommonGrid_MouseWheel(object sender, MouseWheelEventArgs e) => MovePage(e.Delta, ViewModel?.Common);

        /// <summary>
        /// 点击分页圆点切换页面。圆点属于哪个区域由按钮所在的 ItemsControl 决定。
        /// </summary>
        private void ActionPageDot_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: int index } button || ViewModel is not { } vm) return;

            var region = IsWithin(GlobalButtonPanel, button) ? vm.Global
                : IsWithin(CommonButtonPanel, button) ? vm.Common
                : null;
            if (region?.SelectPage(index) == true) RenderRegion(region);
        }

        private static bool IsWithin(DependencyObject ancestor, DependencyObject? node)
        {
            for (var current = node; current != null; current = VisualTreeHelper.GetParent(current))
            {
                if (ReferenceEquals(current, ancestor)) return true;
            }
            return false;
        }

        private void MovePage(int wheelDelta, ActionRegionViewModel? region)
        {
            if (region != null && ViewModel?.MovePage(region, -Math.Sign(wheelDelta)) == true)
                RenderRegion(region);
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
            SetPanelAnimationsPlaying(false);
            HandleAutoReturn(); // 处理自动返回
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
            SetPanelAnimationsPlaying(true);

            Opacity = 1;
            IsHitTestVisible = true;
        }

        private static void SetButtonAnimationPlaying(Button button, bool playing)
        {
            if (button.Content is not Grid grid) return;
            foreach (var image in grid.Children.OfType<Image>())
                if (WpfAnimatedGif.ImageBehavior.GetAnimatedSource(image) != null)
                    PanelAnimationPlayback.SetPlaying(image, playing);
        }

        private void SetPanelAnimationsPlaying(bool playing)
        {
            PanelAnimationPlayback.SetPlaying(BackgroundImage, playing);
            foreach (var button in _buttonsBySlot.Values)
                SetButtonAnimationPlaying(button, playing);
        }

        private void RefreshSlotButton(Button button, ActionSlotViewModel slot, double buttonSize)
        {
            buttonManager.RefreshButtonDisplay(button, slot.Data, buttonSize);
            // Pages can be refreshed while the panel is hidden. Newly created GIFs
            // must inherit the hidden state before their Loaded event starts playback.
            if (_isSilentlyHidden) SetButtonAnimationPlaying(button, false);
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
                var actionManager = new ActionManager();
                await actionManager.DoActionAsync(data, buttonType);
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
                // 模板生成的按钮不再带 Name，改从格位映射取 ID
                if (!SlotByButton.TryGetValue(button, out var slot)) return false;

                AddActionWindow addWindow = new(slot.ButtonId, buttonType, 0); // 创建添加窗口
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
            if (button.Tag is ButtonData buttonData && buttonData.ActionType == ActionType.LoadPlugin)
            {
                if (buttonManager.CheckPluginHasContextMenu(button))  // 扩展是否支持右键菜单
                {
                    buttonManager.TryLoadPluginContextMenu(button, buttonType, this);  // 尝试加载扩展菜单
                    return;
                }
            }

            string menuType = button.Tag is ButtonData ? "OperationMenu" : "CreatActionMenu";
            buttonManager.OpenMenu(button, menuType, this, buttonType);  // 使用默认菜单
        }

        // 允许拖拽
        private void Button_PreviewDragOver(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(typeof(MarketEntry)))
            {
                e.Effects = sender is Button button && SlotByButton.TryGetValue(button, out var slot) && slot.Data is null
                    ? DragDropEffects.Copy : DragDropEffects.None;
                e.Handled = true;
                return;
            }
            buttonManager.Button_PreviewDragOver(sender, e);
        }

        /// <summary>
        /// 处理文件拖拽到按钮上
        /// </summary>
        public void Button_Drop(object sender, DragEventArgs e)
        {
            if (sender is Button button && ViewModel is { } vm && SlotByButton.TryGetValue(button, out var slot))
            {
                if (e.Data.GetDataPresent(typeof(MarketEntry)))
                {
                    e.Handled = true;
                    if (slot.Data is null && e.Data.GetData(typeof(MarketEntry)) is MarketEntry entry)
                        _ = AddMarketPluginAsync(entry, slot.Table, slot.ButtonId);
                    return;
                }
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
        /// 模板生成格位按钮后填充图标与标题。
        /// 之前由代码创建控件时直接调用，现改为在 Loaded 时机执行。
        /// </summary>
        private void ActionSlot_Loaded(object sender, RoutedEventArgs e)
        {
            if (sender is Button button) AttachSlot(button);
        }

        private void ActionSlot_Unloaded(object sender, RoutedEventArgs e)
        {
            if (sender is Button button) DetachSlot(button);
        }

        private void ActionSlot_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is not Button button) return;
            DetachSlot(button);
            if (button.IsLoaded) AttachSlot(button);
        }

        private void AttachSlot(Button button)
        {
            DetachSlot(button);
            if (_isShutdown || button.DataContext is not ActionSlotViewModel slot || ViewModel is not { } vm) return;
            SlotByButton.Add(button, slot);
            _buttonsBySlot[slot] = button;
            slot.PropertyChanged -= OnSlotPropertyChanged;
            slot.PropertyChanged += OnSlotPropertyChanged;
            RefreshSlotButton(button, slot, vm.ButtonSize);
        }

        private void DetachSlot(Button button)
        {
            if (!SlotByButton.TryGetValue(button, out var slot)) return;
            SlotByButton.Remove(button);
            if (_buttonsBySlot.TryGetValue(slot, out var owner) && ReferenceEquals(owner, button))
            {
                _buttonsBySlot.Remove(slot);
                slot.PropertyChanged -= OnSlotPropertyChanged;
            }
        }

        private void OnSlotPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(ActionSlotViewModel.Data)) return;
            if (sender is not ActionSlotViewModel slot || ViewModel is not { } vm) return;

            if (_buttonsBySlot.TryGetValue(slot, out var button))
                RefreshSlotButton(button, slot, vm.ButtonSize);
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
        /// 获取按钮类型。格位上的表名理应由区域在创建格位时设好；
        /// 这里再挡一次空表名，避免它一路传到数据库，变成「删除动作无反应」这种无从定位的故障。
        /// </summary>
        /// <param name="sender"> 按钮对象 </param>
        private string GetButtonType(object sender)
        {
            if (sender is Button button && SlotByButton.TryGetValue(button, out var slot)
                && !string.IsNullOrWhiteSpace(slot.Table))
                return slot.Table;

            return CommonStyle;
        }

        /// <summary>
        /// 更新按钮内容
        /// </summary>
        /// <param name="buttonID"> 按钮ID </param>
        /// <param name="tableName"> 数据库表名 </param>
        public void UpdateButtonContent(int buttonID, string tableName) =>
            UpdateButtonContent(buttonID, tableName, notifyChange: true);

        internal void UpdateButtonContent(int buttonID, string tableName, bool notifyChange)
        {
            if (ViewModel is not { } vm) return;
            var region = tableName == GLOBAL_STYLE ? vm.Global : vm.Common;
            // RefreshSlot raises Data changes for the visible slot, which refreshes its button.
            if (region.Table == tableName) region.RefreshSlot(buttonID);
            if (notifyChange) NotifyActionPageChanged(tableName);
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
            RenderRegion(isGlobal ? vm.Global : vm.Common);
        }

        private void PluginMarketButton_Click(object sender, RoutedEventArgs e)
        {
            if (_pluginMarketPreview is { } existing)
            {
                if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
                existing.Activate();
                return;
            }
            var window = new PluginMarketPreviewWindow(ViewBorder);
            _pluginMarketPreview = window;
            window.AddRequested += entry =>
            {
                var slot = ViewModel?.Common.Slots.FirstOrDefault(s => s.Data is null);
                if (slot is null)
                {
                    MessageBox.Show(window, "当前通用面板没有空位。", "添加插件动作");
                    return;
                }
                _ = AddMarketPluginAsync(entry, slot.Table, slot.ButtonId);
            };
            window.Closed += (_, _) => _pluginMarketPreview = null;
            window.Show();
        }

        private async Task AddMarketPluginAsync(MarketEntry entry, string table, int slot)
        {
            if (_addingMarketPlugin) return;
            _addingMarketPlugin = true;
            Window owner = (Window?)_pluginMarketPreview ?? this;
            void Notice(string message, MessageBoxImage image)
            {
                if (owner.IsVisible) MessageBox.Show(owner, message, "添加插件动作", MessageBoxButton.OK, image);
                else MessageBox.Show(message, "添加插件动作", MessageBoxButton.OK, image);
            }
            try
            {
                bool install = MarketInstaller.FindInstalled(entry.Plugin.Id) is null;
                if (install && MessageBox.Show(owner,
                    $"添加 {entry.Plugin.Name} 需要先安装版本 {entry.Release.Version}。\n" +
                    $"作者：{entry.Plugin.Author}\n来源：{entry.Plugin.Repository}\nSHA-256：{entry.Release.Sha256}\n" +
                    "插件以当前用户权限运行。确认信任并安装？",
                    "确认安装插件", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                string result = await PluginActionAdder.AddAsync(entry, table, slot, install);
                if (result == "已添加插件动作。")
                    UpdateButtonContent(slot, table, notifyChange: false);
                else
                    Notice(result, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                Notice("添加失败。\n" + ex.Message, MessageBoxImage.Warning);
            }
            finally { _addingMarketPlugin = false; }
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
                Source = LucideIcons.CirclePlus,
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
            UpdateService.Current.PropertyChanged -= UpdateStateChanged;

            LayoutUpdated -= PanelLayoutUpdated;
            _lastPanelLayout = null;
            _backgroundFileVersion = null;
            _imageSourceDescriptor?.RemoveValueChanged(BackgroundImage, PanelImageChanged);
            _imageOpacityDescriptor?.RemoveValueChanged(BackgroundImage, PanelImageChanged);
            PanelBackground.Current.Publish(null);

            UnsubscribeStateEvents();

            try { cancellationTokenSource.Cancel(); } catch { }
            try { cancellationTokenSource.Dispose(); } catch { }

            CleanUpResources();
        }

        // 清理所有动态添加的事件处理器
        private void CleanUpEventHandlers()
        {
            foreach (var slot in _buttonsBySlot.Keys)
                slot.PropertyChanged -= OnSlotPropertyChanged;
            _buttonsBySlot.Clear();
            SlotByButton.Clear();
        }

        /// <summary>
        /// 清理窗口资源（在窗口变为不可见时调用）
        /// </summary>
        private void CleanUpResources()
        {
            CleanUpEventHandlers(); // 清理事件处理器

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
