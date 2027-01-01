/* 立项日期：2024.12.16
 *                     _ooOoo_
 *                    o8888888o
 *                    88" . "88
 *                    (| -_- |)
 *                    O\  =  /O
 *                 ____/`---'\____
 *               .'  \\|     |//  `.
 *              /  \\|||  :  |||//  \
 *             /  _||||| -:- |||||-  \
 *             |   | \\\  -  /// |   |
 *             | \_|  ''\---/''  |   |
 *             \      .-\__  `-`  ___/-. /
 *           ___`. .'  /--.--\  `. . __
 *        ."" '<  `.___\_<|>_/___.'  >'"".
 *       | | :  `- \`.;`\ _ /`;.`/ - ` : | |
 *       \  \ `-.   \_ __\ /__ _/   .-` /  /
 *  ======`-.____`-.___\_____/___.-`____.-'======
 *                    `=---='
 *  ^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^
 *              佛祖保佑       永无BUG
 */
using KeyboardHookEventArgs = SharpHook.KeyboardHookEventArgs;
using MouseHookEventArgs = SharpHook.MouseHookEventArgs;
using MouseButton = SharpHook.Data.MouseButton;
using Shortpad.Database.SettingRepositories;
using Hardcodet.Wpf.TaskbarNotification;
using KeyCode = SharpHook.Data.KeyCode;
using System.Runtime.InteropServices;
using Shortpad.Windows.MainWindows;
using Shortpad.Windows.ToolWindows;
using Shortpad.Managers.Platform;
using Shortpad.Helpers.Platform;
using Shortpad.Contracts.Models;
using Shortpad.Database.Upgrade;
using Shortpad.Services.Updates;
using System.Windows.Threading;
using Shortpad.Models.Settings;
using Shortpad.Services.Radial;
using Shortpad.Platform.Files;
using Shortpad.Services.Files;
using System.Windows.Controls;
using Shortpad.Helpers.Common;
using System.Windows.Interop;
using Shortpad.Windows.Menus;
using Shortpad.Database.Core;
using System.Windows.Media;
using System.Windows.Input;
using Shortpad.Helpers.UI;
using System.Diagnostics;
using Shortpad.Managers;
using System.Windows;
using SharpHook.Data;
using Shortpad.Input;
using Shortpad.Mcp;
using SharpHook;
using System.IO;

namespace Shortpad
{
    public partial class App : Application
    {
        #region 常量与字段

        // 常量定义
        private const string DEFAULT_STYLE = "common";
        private const string TASKBAR_STYLE = "taskbar";
        private const string DESKTOP_STYLE = "desktop";
        // 鼠标按下时按当前按键计算一次触发策略；UI 线程上的 10ms 定时器据此处理移动/长按。
        private MouseDownDecision _mouseTimerDecision;
        private bool _mouseLongPressEnabled;

        private Action<string, string> _trayIconChangedHandler; // 托盘图标改变事件
        private readonly static HashSet<KeyCode> _downKeys = new(); // 按下的键集合
        private static readonly object _downKeysGate = new();
        private bool _isOpenKeyClickedOutside = false; // 是否在外部按下了唤出键
        private string _previewRunningPath; // 预览运行图标路径
        private RadialInputHost? radial;
        internal void ReloadRadial() => radial?.Reload();
        private string _previewPausedPath; // 预览暂停图标路径
        private SimpleGlobalHook? hook; // 全局钩子
        private OrderedInputQueue? inputQueue;
        // 暂停/恢复与初始启动互斥，防止重复安装或释放全局钩子时产生竞争。
        private bool hookTransition;
        // 每次暂停都会失效旧 generation，已在队列中的输入回调据此直接丢弃。
        private readonly InputInteractionGate inputGate = new();
        private readonly AsyncLocal<long?> processingInputGeneration = new();

        private long CurrentInputGeneration => processingInputGeneration.Value ?? inputGate.Capture();
        private bool IsInputCurrent(long generation) => inputGate.IsCurrent(generation, AppStateManager.Pause);

        private void PostInput(Action action)
        {
            long generation = inputGate.Capture();
            inputQueue?.Post(() =>
            {
                if (!IsInputCurrent(generation)) return;
                processingInputGeneration.Value = generation;
                try { action(); }
                finally { processingInputGeneration.Value = null; }
            });
        }
        private Task usageWrite = Task.CompletedTask;
        private double unsavedUsageSeconds;
        private TaskbarIcon? taskbarIcon; // 托盘图标
        private static readonly Lazy<HashSet<string>> KnownSystemFontNames = new(
            () => new HashSet<string>(
                Fonts.SystemFontFamilies.Select(f => f.Source),
                StringComparer.Ordinal));

        #endregion

        private IFileImportListener? _fileImportPipe;
        private int _fileImportOpen;

        private bool QueueFileImport(string path)
        {
            if (Interlocked.CompareExchange(ref _fileImportOpen, 1, 0) != 0) return false;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                try { new FileImportWindow(path).ShowDialog(); }
                catch (Exception ex) { AppLog.Error("文件导入窗口失败", ex); }
                finally { Interlocked.Exchange(ref _fileImportOpen, 0); }
            }));
            return true;
        }

        #region 启动与初始化

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e); // 调用基类方法
            bool autoRun = e.Args.Length == 1 && string.Equals(e.Args[0], "-autorun", StringComparison.OrdinalIgnoreCase);
            if (!FileImportPath.TryParseArguments(e.Args, out string? importPath))
            {
                MessageBox.Show("文件导入参数无效。", "Shortpad");
                Shutdown(2);
                return;
            }

            AppLog.Init();
            Shortpad.Helpers.Common.ActivityLog.RegisterWindows();
            AppLog.Info($"程序启动，版本 {VersionHelper.CurrentVersion}");

            // UI 线程上的未处理异常默认会直接结束进程且不留痕迹，这里记录后再交回系统处理
            DispatcherUnhandledException += (_, args) =>
            {
                AppLog.Error("UI 线程未处理异常", args.Exception);
            };
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                    AppLog.Error("后台线程未处理异常", ex);
            };
            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                AppLog.Error("未观察的任务异常", args.Exception);
            };

            // 启动阶段的失败不能静默：任一初始化抛异常都会让程序无提示退出，
            // 这里统一记录并告知用户下一步该看哪里。
            try
            {
                InitializeAppDirectories(); // 初始化应用程序目录

                // 单实例检测先于数据库升级，避免第二个实例修改正在使用的数据库。
                if (!EnsureSingleInstance(importPath, autoRun)) return;

                // 配置导入在单实例检查之后、数据库升级之前应用；
                // 失败时服务会回滚并记录日志，不阻断正常启动。
                ConfigArchiveService.ApplyPendingRestoreIfAny(AppPathHelper.AppDataRoot);

                // 数据库校验要早于依赖它的初始化：MessageWindow 等 UI 会触发
                // AppStateManager 静态初始化并读取数据库，若库已损坏，先弹窗只会
                // 得到 TypeInitializationException 而非可读的失败原因。
                CheckAndUpdateDatabase(); // 检查并升级数据库
                ProcessSceneIndex.Refresh(); // 建立进程场景内存索引，呼出时不再查库

                ThemePreference.Initialize();
                RestoreGlobalFontFamilyFromDatabase(); // 恢复全局字体设置
                ApplyDefaultWindowStyle();
                InitializeMainWindow();
                InitializeTimer(); // 初始化定时器
                InitializeTaskbar(); // 初始化托盘图标
                _ = StartInitialHookAsync();
                _ = InitializeMCPAsync(); // 初始化 MCP 服务
                this.MainWindow = null; // 设置主窗口为null，避免应用程序在没有窗口时退出

                _fileImportPipe = FileImportChannels.CreateListener(QueueFileImport);
                _fileImportPipe.Start();
                if (importPath != null) QueueFileImport(importPath);
                _ = UpdateService.Current.CheckAsync(automaticCheck: true);
                AppLog.Info("启动初始化完成");
            }
            catch (Exception ex)
            {
                AppLog.Error("启动初始化失败", ex);
                MessageBox.Show(
                    $"Shortpad 启动失败：{ex.Message}\n\n日志已写入：\n{AppPathHelper.AppDataRoot}\\logs",
                    "启动失败",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                // Environment.Exit 不会触发 OnExit，失败前已创建的托盘图标和全局钩子
                // 必须在这里显式释放，否则会留下残留的托盘图标与键盘鼠标监听。
                SafeCleanup("失败退出：释放托盘图标", DisposeTaskbarIcon);
                SafeCleanup("失败退出：释放全局钩子", DisposeHook);
                SafeCleanup("失败退出：卸载扩展宿主", () => ActionManager.SharedModuleLoader.UnloadAll());
                SafeCleanup("失败退出：关闭 MCP 服务", () =>
                {
                    var stopTask = Task.Run(async () => await McpServerManager.Instance.StopAsync());
                    stopTask.Wait(TimeSpan.FromSeconds(3));
                });
                SafeCleanup("失败退出：释放单实例互斥锁", SingleInstanceManager.ReleaseMutex);

                // 初始化早期 Shutdown 可能无效，进程会残留；这里直接结束
                Environment.Exit(1);
            }
        }

        public async Task InitializeMCPAsync()
        {
            try
            {
                // 数据库读取放到后台，避免启动阶段在 UI 线程同步访问 SQLite
                var settings = await Task.Run(McpSettingsRepository.GetSettings);
                await Task.Run(() => Shortpad.Database.SettingRepositories.McpPolicyRepository.Initialize(
                    settings.AllowedActionTypes ?? new HashSet<ActionType>()));
                Shortpad.Services.Mcp.McpRuntimeState.SetPolicy(
                    await Task.Run(Shortpad.Database.SettingRepositories.McpPolicyRepository.ReadExclusions));
                Shortpad.Services.Mcp.McpWindowsTargets.Load();

                // 从数据库读取后，立即初始化运行时权限快照
                Shortpad.Services.Mcp.McpRuntimeState.SetAllowed(
                    settings.AllowedActionTypes ?? new HashSet<ActionType>());

                Shortpad.Services.Mcp.McpRuntimeState.SetGrants(
                    await Task.Run(Shortpad.Database.SettingRepositories.McpConsentRepository.Read));

                // 权限判断和日志回调全部指向 McpRuntimeState 静态快照
                var service = new McpActionService(
                    isActionAllowed: Shortpad.Services.Mcp.McpRuntimeState.IsAllowed,
                    isActionGranted: Shortpad.Services.Mcp.McpRuntimeState.IsAllowed,
                    verifiedGrant: Shortpad.Services.Mcp.McpRuntimeState.IsAllowed,
                    external: new Shortpad.Services.Mcp.McpExternalSearchSession(() => McpRequestOrigin.IsLoopback,
                        Shortpad.Services.Mcp.McpWindowsTargets.IsEnabled, Shortpad.Services.Mcp.McpWindowsTargets.List,
                        Shortpad.Services.Mcp.McpWindowsTargets.Read, Shortpad.Services.Mcp.McpWindowsTargets.Authorized,
                        Shortpad.Services.Mcp.McpWindowsTargets.Dispatch,
                        searchRead: Shortpad.Services.Mcp.McpWindowsTargets.ReadForSearch),
                    onCallLogged: Shortpad.Services.Mcp.McpRuntimeState.AddLog);

                McpServerManager.Instance.ConfigureActionService(service);

                if (!settings.IsEnabled)
                {
                    AppStateManager.IsMcpServerRunning = false;
                    return;
                }

                // 先启动成功再标记运行中，避免启动失败后界面仍显示"运行中"
                await McpServerManager.Instance.StartAsync(new McpServerOptions(
                    Port: settings.Port,
                    AllowLanAccess: settings.AllowLanAccess,
                    AccessToken: settings.AccessToken,
                    RateLimitPerMinute: settings.RateLimitPerMinute));

                AppStateManager.IsMcpServerRunning = McpServerManager.Instance.IsRunning;
                if (AppStateManager.IsMcpServerRunning)
                {
                    _ = WarmMcpIndexesAsync(settings.AllowedActionTypes?.Count > 0);
                }
            }
            catch (Exception ex)
            {
                AppStateManager.IsMcpServerRunning = false;
                await McpServerManager.Instance.StopAsync();
                // 局域网无令牌等配置问题会走到这里，需记录原因而不是静默忽略
                AppLog.Error("MCP 服务启动失败", ex);
            }
        }

        private static async Task WarmMcpIndexesAsync(bool warmActions)
        {
            if (warmActions)
            {
                try { await Shortpad.Services.Search.WindowsSearchService.WarmActionsAsync().ConfigureAwait(false); }
                catch (Exception ex) { AppLog.Error("MCP 动作索引预热失败", ex); }
            }
            await Shortpad.Services.Mcp.McpWindowsTargets.WarmApplicationsAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// 初始化应用程序目录
        /// </summary>
        private void InitializeAppDirectories() => AppPathHelper.EnsureAllDirectoriesExist();

        /// <summary>
        /// 互斥锁，确保单例运行。
        /// 仅在当前进程是新实例时返回 true；已有实例时提示并退出，返回 false。
        /// </summary>
        private bool EnsureSingleInstance(string? importPath, bool autoRun)
        {
            string mutexName = VersionHelper.CurrentVersion; // 互斥锁唯一标识
            bool isNewInstance = SingleInstanceManager.CheckForOtherInstances(mutexName, out _); // 检查是否是新实例
            if (isNewInstance) return true;

            if (importPath != null)
            {
                bool forwarded = Task.Run(() => FileImportChannels.ForwardAsync(importPath)).GetAwaiter().GetResult();
                if (!forwarded)
                    MessageBox.Show("无法转发文件。请确认 Shortpad 已更新并运行、文件存在，且没有其他导入窗口。", "Shortpad");
                Environment.Exit(forwarded ? 0 : 1);
                return false;
            }

            AppLog.Warn("检测到已有实例在运行，当前实例退出");
            if (autoRun)
            {
                Environment.Exit(0);
                return false;
            }

            try
            {
                var messageWindow = new MessageWindow("Shortpad", "Shortpad已经在运行，不能启动多个实例！", startupSafe: true)
                {
                    ShowInTaskbar = true
                };
                messageWindow.ShowDialog();
            }
            catch (Exception ex)
            {
                // 主题初始化失败时仍能显示单实例提示。
                AppLog.Error("显示单实例提示窗口失败", ex);
                MessageBox.Show("Shortpad 已经在运行，不能启动多个实例。", "Shortpad",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }

            Environment.Exit(0);
            return false;
        }

        /// <summary>
        /// 检查并升级数据库
        /// </summary>
        private void CheckAndUpdateDatabase()
        {
            var databaseUpdater = new DatabaseUpdateManager();

            if (databaseUpdater.CheckAndUpgradeDatabase()) return;

            // 升级失败时数据已回滚到升级前状态，继续启动可能让新旧结构混用，
            // 因此明确告知并退出，而不是静默带着未升级的库运行。
            AppLog.Error("数据库升级失败，已回滚，程序将退出");
            MessageBox.Show(
                "数据库升级失败，已自动恢复到升级前状态。\n\n" +
                "为避免新旧数据结构混用导致数据异常，程序将退出。\n" +
                "请查看 logs 目录中的日志，或在排除问题后重试。",
                "数据库升级失败",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            // 此处仍在初始化早期，Shutdown 可能不会真正结束进程
            Environment.Exit(1);
        }

        /// <summary>
        /// 初始化托盘图标
        /// </summary>
        private void InitializeTaskbar()
        {
            var icon = AppStateManager.TrayIcon; // 设置托盘图标
            Current.Resources["AppIcon"] = icon; // 设置应用图标
            taskbarIcon = new TaskbarIcon // 创建托盘图标
            {
                IconSource = icon, // 设置图标
                ToolTipText = "Shortpad" // 设置提示文本
            }; // 创建托盘图标

            taskbarIcon.TrayLeftMouseDown += ShowMainWindow; // 左键单击弹出功能面板
            taskbarIcon.TrayRightMouseDown += ShowCustomMenu; // 右键单击弹出菜单栏
            taskbarIcon.TrayMouseDoubleClick += PauseShortpad; // 双击暂停Shortpad

            _trayIconChangedHandler = (running, paused) =>
            {
                _previewRunningPath = running;
                _previewPausedPath = paused;
                taskbarIcon.IconSource = AppStateManager.GetTrayIcon(_previewRunningPath, _previewPausedPath, AppStateManager.Pause);
            };
            AppStateManager.TrayIconChanged += _trayIconChangedHandler;
        }

        /// <summary>
        /// 弹出消息提醒
        /// </summary>
        private void ShowNotification()
        {
            if (AppStateManager.Conventions?.ShowNotification == true) // 如果设置中允许显示消息提醒
            {
                var toast = new ToastManager(); // 消息提醒管理器
                toast.Show("成功启动！", ToastType.Common); // 弹出消息提醒
            }
        }

        /// <summary>
        /// 启动时预初始化主窗口
        /// </summary>
        private void InitializeMainWindow()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(async () =>
            {
                if (AppStateManager.MainWindowInstance != null) return;
                try
                {
                    var win = new MainWindow();
                    AppStateManager.MainWindowInstance = win;
                    await win.InitializeAsync(); // 或原来的 win.Initialize()
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    win.PrewarmFirstShow(); // 付掉首次 Show 的成本
                }
                catch (Exception ex)
                {
                    AppStateManager.MainWindowInstance = null;
                    // 这里静默失败会让主窗存在但不可见，必须记录才能定位
                    AppLog.Error("主窗口初始化失败", ex);
                }

                var idle = Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;
                await Task.WhenAny(idle, Task.Delay(1500));
                ShowNotification();
            }));
        }

        /// <summary>
        /// 
        /// </summary>
        private static void ApplyDefaultWindowStyle()
        {
            // 取出应用级资源中 TargetType 为 Window 的那个样式
            var windowStyle = (Style)Current.FindResource(typeof(Window));
            FrameworkElement.StyleProperty.OverrideMetadata(
                typeof(Window),
                new FrameworkPropertyMetadata(windowStyle));

            AppThemeHelper.Initialize(AppStateManager.IsDarkMode);
        }

        /// <summary>
        /// 重载全局字体设置
        /// </summary>
        private void RestoreGlobalFontFamilyFromDatabase()
        {
            ApplyGlobalFontFromDatabase();
        }

        /// <summary>
        /// 按当前生效主题读取字体并刷新全局字体资源。
        /// 主题切换后必须调用，否则会沿用另一主题的字体。
        /// </summary>
        internal static void ApplyGlobalFontFromDatabase()
        {
            if (Application.Current == null) return; // 应用未就绪（如测试或退出中）时跳过

            // 主题只存在于内存（菜单里切换 IsDarkMode），数据库的 IsDarkTheme 不随切换更新，
            // 所以必须用内存里的当前主题去点名读取，不能走「按数据库标记自动选择」的入口，
            // 否则切换后会读到上一个主题的字体，表现为字体没变。
            string activeTheme = AppThemeHelper.GetActiveThemeName(AppStateManager.IsDarkMode);
            var appearance = AppearanceRepository.GetAppearanceSettingsByTheme(activeTheme).FirstOrDefault();
            if (appearance == null)
            {
                var toast = new ToastManager();
                toast.Show("获取字体设置失败！", ToastType.Error);
                return;
            }
            string defaultFontMarker = "(系统默认)";
            string font1 = appearance.Font1;
            string font2 = appearance.Font2;

            bool isDefault1 = string.IsNullOrWhiteSpace(font1) || font1 == defaultFontMarker;
            bool isDefault2 = string.IsNullOrWhiteSpace(font2) || font2 == defaultFontMarker;

            // 默认字体不需要枚举系统字体；仅在配置了自定义字体时校验一次并缓存结果
            if (!isDefault1 || !isDefault2)
            {
                var availableFonts = KnownSystemFontNames.Value;
                if (!isDefault1 && !availableFonts.Contains(font1)) isDefault1 = true;
                if (!isDefault2 && !availableFonts.Contains(font2)) isDefault2 = true;
            }

            var fontFamily = (isDefault1, isDefault2) switch
            {
                (false, false) => new FontFamily($"{font1}, {font2}"),
                (false, true) => new FontFamily(font1),
                (true, false) => new FontFamily(font2),
                _ => new FontFamily("微软雅黑, Segoe UI, sans-serif")
            };
            Application.Current.Resources["GlobalFontFamily"] = fontFamily; // 设置全局资源
        }

        /// <summary>
        /// 主题切换后按新主题重设全局字体。
        /// 字体资源是程序级共享的，不随主题自动切换，需显式刷新。
        /// </summary>
        internal static void RefreshGlobalFontForActiveTheme() => ApplyGlobalFontFromDatabase();


        /// <summary>
        /// 初始化定时器
        /// </summary>
        private void InitializeTimer()
        {
            AppStateManager.StartTime = DateTime.Now; // 记录应用启动时间
            AppStateManager.RecordedTime = AppStateManager.StartTime; // 记录应用记录时间

            // 初始化定时器
            AppStateManager.Timer.Interval = TimeSpan.FromMinutes(5); // 每 5 分钟更新一次
            AppStateManager.Timer.Tick += Timer_Tick; // 每 5 分钟触发一次
            AppStateManager.Timer.Start(); // 启动定时器

            // 初始化按键计时器
            AppStateManager.PressTimer.Interval = TimeSpan.FromMilliseconds(10); // 每 10 毫秒检查一次
            AppStateManager.PressTimer.Tick += PressTimer_Tick; // 计时器回调
        }

        #endregion

        #region 全局钩子与按键判定

        /// <summary>后台启动全局钩子；失败时切换为暂停态并提示用户，避免应用看似可用但无输入。</summary>
        private async Task StartInitialHookAsync()
        {
            hookTransition = true;
            try { await InitializeHookAsync(); }
            catch (Exception ex)
            {
                AppStateManager.Pause = true;
                inputGate.Invalidate();
                AppLog.Error("启动全局输入失败", ex);
                new ToastManager().Show("全局输入启动失败，请尝试恢复 Shortpad。", ToastType.Warning);
            }
            finally { hookTransition = false; }
        }

        // RunAsync 的任务在钩子停止时结束，使用 HookEnabled 确认启动。
        /// <summary>释放旧钩子后重新创建输入队列和全局钩子，并同步装载轮盘输入配置。</summary>
        private async Task InitializeHookAsync()
        {
            if (hook != null) DisposeHook();
            // 径向手势使用独立策略；面板的可选全屏规则
            // 不得在最大化或全屏应用中禁用轮盘。
            radial ??= new RadialInputHost(Dispatcher, () => !IsBannedFromShortpad() && !TestButtonHoverState.IsHovered);
            radial.Reload();
            inputQueue = new OrderedInputQueue(ex => AppLog.Error("处理输入事件失败", ex));
            var current = new SimpleGlobalHook();
            hook = current;
            // 轮盘同步处理抑制，旧处理器按到达顺序在后台执行。
            hook.KeyPressed += OrderedKeyPressed;
            hook.KeyReleased += OrderedKeyReleased;
            hook.MouseMoved += OrderedMouseMoved;
            hook.MouseDragged += OrderedMouseMoved;
            hook.MousePressed += OrderedMousePressed;
            hook.MouseReleased += OrderedMouseReleased;
            var enabled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnEnabled(object? sender, HookEventArgs args) => enabled.TrySetResult();
            current.HookEnabled += OnEnabled;
            try
            {
                var lifetime = current.RunAsync();
                var first = await Task.WhenAny(enabled.Task, lifetime, Task.Delay(TimeSpan.FromSeconds(5)));
                if (first == lifetime)
                {
                    await lifetime;
                    throw new InvalidOperationException("全局输入在启动完成前停止。");
                }
                if (first != enabled.Task) throw new TimeoutException("全局输入启动超时。");
                await enabled.Task;
                if (lifetime.IsCompleted)
                {
                    await lifetime;
                    throw new InvalidOperationException("全局输入启动后立即停止。");
                }
                _ = ObserveHookAsync(current, lifetime);
            }
            catch
            {
                if (ReferenceEquals(hook, current)) DisposeHook();
                throw;
            }
            finally { current.HookEnabled -= OnEnabled; }
        }

        private async Task ObserveHookAsync(SimpleGlobalHook current, Task lifetime)
        {
            Exception? failure = null;
            try { await lifetime; }
            catch (Exception ex) { failure = ex; }
            if (!ReferenceEquals(hook, current)) return;
            AppStateManager.Pause = true;
            inputGate.Invalidate();
            try { radial?.Suspend(); }
            catch (Exception ex) { AppLog.Error("暂停轮盘失败", ex); }
            try { DisposeHook(); }
            catch (Exception ex) { AppLog.Error("清理全局输入失败", ex); }
            finally { ResetInteractionState(); }
            if (failure != null) AppLog.Error("全局输入意外停止", failure);
            if (taskbarIcon != null) taskbarIcon.IconSource = AppStateManager.TrayIcon;
            new ToastManager().Show("全局输入已停止，请尝试恢复 Shortpad。", ToastType.Warning);
        }

        private void OrderedKeyPressed(object? sender, KeyboardHookEventArgs e)
        {
            if (radial?.Key(e, true) == true) return;
            DateTime time = DateTime.Now;
            KeyCode key = e.Data.KeyCode;
            PostInput(() => Hook_KeyPressed(key, time));
        }

        private void OrderedKeyReleased(object? sender, KeyboardHookEventArgs e)
        {
            if (radial?.Key(e, false) == true) return;
            DateTime time = DateTime.Now;
            KeyCode key = e.Data.KeyCode;
            PostInput(() => Hook_KeyReleased(key, time));
        }

        private void OrderedMouseMoved(object? sender, MouseHookEventArgs e) => radial?.Move(e);

        private readonly HashSet<MouseButton> panelOwnedButtons = new();
        private readonly HashSet<MouseButton> radialOwnedButtons = new();

        private static bool IsRadialSuppressible(MouseButton button) =>
            button is MouseButton.Button2 or MouseButton.Button4 or MouseButton.Button5;

        private bool OwnsPanelSideButton(MouseButton button)
        {
            if (AppStateManager.Pause || !CanProcessHook()) return false;
            var conditions = AppStateManager.OpenMainWindowConditions;
            return conditions != null && (button == MouseButton.Button4 && conditions.OpenMainWindowByX1MouseClick ||
                button == MouseButton.Button5 && conditions.OpenMainWindowByX2MouseClick);
        }

        private void OrderedMousePressed(object? sender, MouseHookEventArgs e)
        {
            var route = radial?.MouseButton(e, true) ?? RadialMouseRoute.Pass;
            if (route == RadialMouseRoute.Observed && IsRadialSuppressible(e.Data.Button))
            {
                radialOwnedButtons.Add(e.Data.Button);
                e.SuppressEvent = true;
            }
            if (route != RadialMouseRoute.Pass) return;
            if (!e.IsEventSimulated &&
                e.Data.Button is MouseButton.Button4 or MouseButton.Button5 && OwnsPanelSideButton(e.Data.Button))
            {
                panelOwnedButtons.Add(e.Data.Button);
                e.SuppressEvent = true;
            }
            DateTime time = DateTime.Now;
            var mouse = new LegacyMouseInput(e.Data.Button, e.Data.X, e.Data.Y);
            PostInput(() => Hook_MousePressed(mouse, time));
        }

        private void OrderedMouseReleased(object? sender, MouseHookEventArgs e)
        {
            if (!e.IsEventSimulated && radialOwnedButtons.Remove(e.Data.Button))
            {
                var ownedRoute = radial?.MouseButton(e, false) ?? RadialMouseRoute.Pass;
                e.SuppressEvent = true;
                if (ownedRoute == RadialMouseRoute.Click)
                    RadialDesktop.ReplayClick(e.Data.Button);
                return;
            }
            if (!e.IsEventSimulated && panelOwnedButtons.Remove(e.Data.Button))
            {
                e.SuppressEvent = true;
                DateTime panelTime = DateTime.Now;
                var panelMouse = new LegacyMouseInput(e.Data.Button, e.Data.X, e.Data.Y);
                PostInput(() => Hook_MouseReleased(panelMouse, panelTime));
                return;
            }
            var route = radial?.MouseButton(e, false) ?? RadialMouseRoute.Pass;
            if (route != RadialMouseRoute.Pass) return;
            DateTime time = DateTime.Now;
            var mouse = new LegacyMouseInput(e.Data.Button, e.Data.X, e.Data.Y);
            PostInput(() => Hook_MouseReleased(mouse, time));
        }

        // 鼠标按下事件
        private readonly record struct LegacyMouseInput(MouseButton Button, int X, int Y);

        private void Hook_MousePressed(LegacyMouseInput e, DateTime time)
        {
            // 按下时若在测试按钮上：清空残留的按下时间并直接忽略本次按下
            if (TestButtonHoverState.IsHovered)
            {
                AppStateManager.MousePressStartTime = null;
                _isOpenKeyClickedOutside = false;
                return;
            }

            AppStateManager.MousePressStartTime = time;
            IsMouseClickOutsideMainWindow(e); // 点击落在已显示的 MainWindow 外部则隐藏
            if (!CanProcessHook()) return;

            var openMainWindowConditions = AppStateManager.OpenMainWindowConditions;
            if (LegacyTriggerPolicy.CtrlMouseToggle(ToTriggerButton(e.Button), GetCtrlKeyState(),
                TriggerOptions(openMainWindowConditions)))
            {
                HideOrShowMainWindow();
                return;
            }

            ProcessMouseButtonPress(e.Button, openMainWindowConditions);
        }

        /// <summary>
        /// 判断指定的鼠标按键在当前设置下是否属于“唤出键”（在外部点击时应直接显示主窗口）
        /// </summary>
        private static TriggerMouseButton ToTriggerButton(MouseButton button) => button switch
        {
            MouseButton.Button2 => TriggerMouseButton.Right,
            MouseButton.Button3 => TriggerMouseButton.Middle,
            MouseButton.Button4 => TriggerMouseButton.X1,
            MouseButton.Button5 => TriggerMouseButton.X2,
            _ => TriggerMouseButton.Other
        };

        private static LegacyTriggerOptions TriggerOptions(OpenMainWindow o) => new(
            o.OpenMainWindowByMiddleMouseClick, o.OpenMainWindowByMiddleMouseClickLonger,
            o.OpenMainWindowByRightMouseClickLonger, o.OpenMainWindowByRightMouseClick_Move,
            o.OpenMainWindowByX1MouseClick, o.OpenMainWindowByX2MouseClick,
            o.OpenMainWindowByCtrl, o.OpenMainWindowByCtrl_RightMouseClick,
            o.OpenMainWindowByCtrl_MiddleMouseClick);

        private bool IsTriggerKeyForOutside(MouseButton button, OpenMainWindow conditions) =>
            LegacyTriggerPolicy.IsOutsideTrigger(ToTriggerButton(button), TriggerOptions(conditions));

        /// <summary>
        /// 检测鼠标点击是否在MainWindow外部
        /// </summary>
        private void IsMouseClickOutsideMainWindow(LegacyMouseInput e)
        {
            _isOpenKeyClickedOutside = false; // 每次按下重置标志位
            var win = AppStateManager.MainWindowInstance;
            if (win == null || win.IsHiddenOrInvisible || AppStateManager.MainWindowPinned || AppStateManager.Pause)
                return;

            bool isInside = Dispatcher.Invoke(() =>
            {
                if (win.IsHiddenOrInvisible || !win.IsLoaded) return true;
                return win.IsPointInsideMainWindowOrMenus(e.X, e.Y);
            });

            if (!isInside)
            {
                _isOpenKeyClickedOutside = IsTriggerKeyForOutside(e.Button, AppStateManager.OpenMainWindowConditions);

                if (!_isOpenKeyClickedOutside)
                {
                    // 其他按键点击外部：照常隐藏并清理状态
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (!win.IsHiddenOrInvisible)
                        {
                            win.HideWindowSilently();
                            ResetInteractionState();
                        }
                    }));
                }
            }
        }

        // 鼠标松开事件
        private void Hook_MouseReleased(LegacyMouseInput e, DateTime time)
        {
            AppStateManager.PressTimer?.Stop();
            _mouseTimerDecision = MouseDownDecision.None;
            _mouseLongPressEnabled = false;
            if (!AppStateManager.MousePressStartTime.HasValue) return;

            var conventions = AppStateManager.Conventions;
            var openMainWindowConditions = AppStateManager.OpenMainWindowConditions;

            // 当场计算精确的鼠标按住时长，并立刻清空
            TimeSpan pressDuration = time - AppStateManager.MousePressStartTime.Value;
            AppStateManager.MousePressStartTime = null;

            ProcessMouseButtonRelease(e.Button, openMainWindowConditions, conventions, pressDuration);
        }

        // 按键按下事件
        private void Hook_KeyPressed(KeyCode key, DateTime time)
        {
            lock (_downKeysGate)
                if (!_downKeys.Add(key)) return;
            AppStateManager.KeyPressStartTime = time;

            if (!CanProcessHook()) return;

            var openMainWindowConditions = AppStateManager.OpenMainWindowConditions;
            ProcessControlKeyPress(key, openMainWindowConditions);
        }

        // 按键松开事件
        private void Hook_KeyReleased(KeyCode key, DateTime time)
        {
            lock (_downKeysGate) _downKeys.Remove(key);

            if (!AppStateManager.KeyPressStartTime.HasValue) return;

            TimeSpan pressDuration = time - AppStateManager.KeyPressStartTime.Value;
            AppStateManager.KeyPressStartTime = null;

            if (!CanProcessHook()) return;

            var conventions = AppStateManager.Conventions;
            var openMainWindowConditions = AppStateManager.OpenMainWindowConditions;

            if (!IsOtherKeyDown())
                ProcessControlKeyRelease(key, openMainWindowConditions, conventions, pressDuration);
        }

        /// <summary>
        /// 判断是否有除Ctrl以外的其他任意按键被按下
        /// </summary>
        private bool IsOtherKeyDown()
        {
            lock (_downKeysGate)
            {
                foreach (var key in _downKeys)
                    if (key != KeyCode.VcLeftControl && key != KeyCode.VcRightControl) return true;
            }
            return false;
        }

        /// <summary>
        /// 判断是否可以处理钩子
        /// 如果禁用Shortpad或全屏禁用Shortpad或鼠标在测试按键区域上，返回
        /// </summary>
        private bool CanProcessHook() => IsInputCurrent(CurrentInputGeneration) && !IsBannedFromShortpad() && !FullScreenDisable() && !TestButtonHoverState.IsHovered;

        /// <summary>
        /// 判断是否是 Ctrl 键
        /// </summary>
        private bool IsCtrlKey(KeyCode keyCode) => keyCode == KeyCode.VcLeftControl || keyCode == KeyCode.VcRightControl;

        /// <summary>
        /// 获取 Ctrl 键状态
        /// </summary>
        public static bool GetCtrlKeyState()
        {
            lock (_downKeysGate)
                return _downKeys.Contains(KeyCode.VcLeftControl) || _downKeys.Contains(KeyCode.VcRightControl);
        }

        #endregion

        #region 计时器与长按处理

        /// <summary>
        /// 按键计时器的回调
        /// </summary>
        private void PressTimer_Tick(object sender, EventArgs e)
        {
            if (AppStateManager.Pause) { ResetInteractionState(); return; }
            // 只要鼠标或键盘有一个有时间记录，就继续处理
            if (!AppStateManager.KeyPressStartTime.HasValue && !AppStateManager.MousePressStartTime.HasValue)
            {
                AppStateManager.PressTimer.Stop();
                return;
            }
            var conventions = AppStateManager.Conventions;
            var openMainWindowConditions = AppStateManager.OpenMainWindowConditions;
            ProcessLongPressAndMouseMove(conventions);
        }

        /// <summary>
        /// 处理长按和鼠标移动
        /// </summary>
        /// <param name="conventions"> 设置 </param>
        private void ProcessLongPressAndMouseMove(Convention conventions)
        {
            if (_mouseTimerDecision == MouseDownDecision.PrepareWithMoveTimer)
                ProcessMouseMove(conventions); // 处理鼠标移动事件
            if (_mouseLongPressEnabled && AppStateManager.MousePressStartTime.HasValue)
                ProcessLongPress(conventions);
        }

        /// <summary>
        /// 处理长按事件
        /// </summary>
        /// <param name="conventions"> 设置 </param>
        private void ProcessLongPress(Convention conventions)
        {
            // 检查鼠标长按
            if (AppStateManager.MousePressStartTime.HasValue)
            {
                TimeSpan duration = DateTime.Now - AppStateManager.MousePressStartTime.Value;
                if (LegacyTriggerPolicy.LongPress(duration.TotalMilliseconds, conventions.LongPressThreshold))
                {
                    HideOrShowMainWindow();
                    _mouseTimerDecision = MouseDownDecision.None;
                    AppStateManager.MousePressStartTime = null; // 清空防止重复触发
                    AppStateManager.PressTimer.Stop();
                    return;
                }
            }

        }

        /// <summary>
        /// 处理鼠标移动事件
        /// </summary>
        /// <param name="conventions"> 设置 </param>
        private void ProcessMouseMove(Convention conventions)
        {
            var currentPosition = new System.Windows.Point(
                System.Windows.Forms.Cursor.Position.X,
                System.Windows.Forms.Cursor.Position.Y
            ); // 获取当前鼠标位置

            double offsetX = currentPosition.X - AppStateManager.StartPosition.X; // 计算水平偏移量
            double offsetY = currentPosition.Y - AppStateManager.StartPosition.Y; // 计算垂直偏移量
            double distance = Math.Sqrt(offsetX * offsetX + offsetY * offsetY); // 计算移动距离
            if (LegacyTriggerPolicy.MouseMoved(distance, conventions.MouseMovePixels)) // 如果移动距离大于设置像素值
            {
                HideOrShowMainWindow();
                _mouseTimerDecision = MouseDownDecision.None;
                AppStateManager.MousePressStartTime = null;
                AppStateManager.PressTimer.Stop();
            }
        }

        // 定时器每5min保存使用时长
        private void Timer_Tick(object sender, EventArgs e)
        {
            var now = DateTime.Now;
            QueueUsageSave(Math.Max(0, (now - AppStateManager.RecordedTime).TotalSeconds));
            AppStateManager.RecordedTime = now;
        }

        // 调用来自 UI 线程。串联写入，使退出时可以刷新这些记录
        // 而不会与定时保存发生竞争；失败的增量会保持待处理状态。
        private void QueueUsageSave(double seconds)
        {
            usageWrite = usageWrite.ContinueWith(_ =>
            {
                unsavedUsageSeconds += seconds;
                if (unsavedUsageSeconds <= 0) return;
                try
                {
                    ConventionRepository.AddTotalUsageTime(unsavedUsageSeconds);
                    unsavedUsageSeconds = 0;
                }
                catch (Exception ex) { AppLog.Error("保存使用时长失败", ex); }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        #endregion

        #region 动作响应逻辑

        /// <summary>
        /// 处理鼠标按下事件
        /// </summary>
        private void ProcessMouseButtonPress(MouseButton button, OpenMainWindow conditions)
        {
            // 每次按下都重置计时器并按“当前按键 + 当前设置”重新计算，避免沿用上一次判断。
            AppStateManager.PressTimer.Stop();
            _mouseTimerDecision = LegacyTriggerPolicy.MouseDown(ToTriggerButton(button), TriggerOptions(conditions));
            _mouseLongPressEnabled = LegacyTriggerPolicy.MouseLongPressEnabled(ToTriggerButton(button), TriggerOptions(conditions));
            switch (_mouseTimerDecision)
            {
                case MouseDownDecision.PrepareWithMoveTimer:
                    RecordMousePosition();
                    AppStateManager.PressTimer.Start();
                    _ = PrepareMainWindowAsync();
                    break;
                case MouseDownDecision.PrepareWithTimer:
                    AppStateManager.PressTimer.Start();
                    _ = PrepareMainWindowAsync();
                    break;
                case MouseDownDecision.Prepare:
                    if (_mouseLongPressEnabled) AppStateManager.PressTimer.Start();
                    _ = PrepareMainWindowAsync();
                    break;
            }
        }

        /// <summary>
        /// 处理鼠标松开事件
        /// </summary>
        private void ProcessMouseButtonRelease(MouseButton button, OpenMainWindow conditions, Convention conventions, TimeSpan pressDuration)
        {
            // 如果按住时长超过了长按阈值，则不走短按唤出的逻辑
            if (LegacyTriggerPolicy.MouseRelease(ToTriggerButton(button), TriggerOptions(conditions),
                pressDuration.TotalMilliseconds, conventions.LongPressThreshold))
            {
                if (_isOpenKeyClickedOutside)
                {
                    ShowMainWindowAsyncSafe(AppStateManager.MainWindowInstance);
                }
                else
                {
                    HideOrShowMainWindow();
                }
            }
        }

        /// <summary>
        /// 处理 Ctrl 按键按下事件
        /// </summary>
        private void ProcessControlKeyPress(KeyCode keyCode, OpenMainWindow conditions)
        {
            var win = AppStateManager.MainWindowInstance;
            if (LegacyTriggerPolicy.PrepareOnCtrl(IsCtrlKey(keyCode), win == null || win.IsHiddenOrInvisible,
                TriggerOptions(conditions)))
                _ = PrepareMainWindowAsync();
        }

        /// <summary>
        /// 处理 Ctrl 按键松开事件
        /// </summary>
        private void ProcessControlKeyRelease(KeyCode keyCode, OpenMainWindow conditions, Convention conventions, TimeSpan pressDuration)
        {
            if (LegacyTriggerPolicy.CtrlRelease(IsCtrlKey(keyCode), false, TriggerOptions(conditions),
                pressDuration.TotalMilliseconds, conventions.LongPressThreshold))
                HideOrShowMainWindow();
        }

        // 记录鼠标位置
        private void RecordMousePosition()
        {
            AppStateManager.StartPosition = new System.Windows.Point(
                System.Windows.Forms.Cursor.Position.X, // 鼠标位置
                System.Windows.Forms.Cursor.Position.Y // 鼠标位置
            ); // 记录鼠标位置
        }

        #endregion

        #region 窗口控制与位置判定

        /// <summary>
        /// 判断是否全屏禁用Shortpad
        /// </summary>
        private bool FullScreenDisable()
        {
            try
            {
                var blacklistSettings = AppStateManager.BlacklistSettings;
                if (blacklistSettings == null || !blacklistSettings.DisableOnFullScreen)
                    return false;

                if (!WindowHelper.IsFullScreen())
                    return false;

                var ruleSet = AppStateManager.BlacklistRules;

                // 在白名单中则全屏时不禁用
                if (!ruleSet.HasWhitelistRules)
                    return true;

                var foreground = ProcessIdentityHelper.GetForeground();
                if (ruleSet.IsWhitelisted(foreground))
                    return false;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 判断是否禁用Shortpad
        /// </summary>
        private bool IsBannedFromShortpad()
        {
            try
            {
                var ruleSet = AppStateManager.BlacklistRules;
                if (!ruleSet.HasBlacklistRules)
                    return false;

                return ruleSet.IsBlacklisted(ProcessIdentityHelper.GetForeground());
            }
            catch
            {
                return false;
            }
        }

        // 弹出主窗口
        public async void ShowMainWindow(object sender, RoutedEventArgs e)
        {
            var win = await PrepareMainWindowAsync(forceCondition: 2, manual: true);
            if (win != null) ShowMainWindowInstance(win, 2);
        }

        /// <summary>
        /// 准备主窗口：决定场景类型、定位、兜底创建实例。不显示
        /// 可在任意线程调用，返回时已回到 UI 线程。
        /// </summary>
        private async Task<MainWindow?> PrepareMainWindowAsync(int? forceCondition = null, bool manual = false)
        {
            long generation = CurrentInputGeneration;
            if (!manual && !IsInputCurrent(generation)) return null;
            string windowType = await Task.Run(() => DetermineWindowType() ?? DEFAULT_STYLE)
                .ConfigureAwait(false);

            return await Dispatcher.InvokeAsync(() =>
            {
                if (!manual && !IsInputCurrent(generation)) return null;
                var win = AppStateManager.MainWindowInstance;
                if (win == null)
                {
                    win = new MainWindow();
                    try { win.Initialize(); } catch { }
                    AppStateManager.MainWindowInstance = win;
                }

                AppStateManager.CommonState = windowType;

                int conditions = forceCondition ?? AppStateManager.OpenMainWindowConditions.WindowStartupLocation;

                // 只有首次创建句柄前，才在此时设置初始位置
                if (new WindowInteropHelper(win).Handle == IntPtr.Zero)
                {
                    if (conditions == 1)
                        win.ShouldCenterAtMouseOnShow = true;
                    else if (conditions == 2)
                        win.ShouldCenterOnScreenOnShow = true;
                    else
                        SetMainWindowPosition(win, conditions);
                }

                return win;
            });
        }

        /// <summary>
        /// 显示并激活主窗口。要求 UI 线程调用
        /// </summary>
        private void ShowMainWindowInstance(MainWindow win, int? forceCondition = null)
        {
            if (win == null) return;

            // 在 Show 之前，瞬间把窗口移动到正确位置
            if (new WindowInteropHelper(win).Handle != IntPtr.Zero)
            {
                int conditions = forceCondition ?? AppStateManager.OpenMainWindowConditions.WindowStartupLocation;
                SetMainWindowPosition(win, conditions);
            }

            win.ShowWindowSilently();

            if (!double.IsNaN(win.Left)) AppStateManager.Left = (float)win.Left;
            if (!double.IsNaN(win.Top)) AppStateManager.Top = (float)win.Top;

            ResetInteractionState();
        }

        /// <summary>
        /// 切换主窗口显示状态。要求 UI 线程调用
        /// </summary>
        private void ToggleMainWindow()
        {
            var win = AppStateManager.MainWindowInstance;
            if (win == null) return;
            if (!win.IsHiddenOrInvisible)
            {
                if (AppStateManager.MainWindowPinned) return;
                win.HideWindowSilently();
                ResetInteractionState();
            }
            else
            {
                ShowMainWindowInstance(win);
            }
        }

        /// <summary>
        /// 关闭或显示主窗口。可从任意线程调用。
        /// </summary>
        public void HideOrShowMainWindow()
        {
            long generation = CurrentInputGeneration;
            void ToggleIfCurrent() { if (IsInputCurrent(generation)) ToggleMainWindow(); }
            if (Dispatcher.CheckAccess()) ToggleIfCurrent();
            else Dispatcher.BeginInvoke(new Action(ToggleIfCurrent), DispatcherPriority.Normal);
        }

        /// <summary>
        /// 异步安全地显示主窗口（回到 UI 线程）
        /// </summary>
        private void ShowMainWindowAsyncSafe(MainWindow win)
        {
            if (win == null) return;
            long generation = CurrentInputGeneration;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (IsInputCurrent(generation)) ShowMainWindowInstance(win);
            }), DispatcherPriority.Normal);
        }

        /// <summary>
        /// 重置所有按键/鼠标的计时与状态，结束本次交互
        /// </summary>
        private void ResetInteractionState()
        {
            _mouseTimerDecision = MouseDownDecision.None;
            _mouseLongPressEnabled = false;
            AppStateManager.KeyPressStartTime = null;
            AppStateManager.MousePressStartTime = null;
            AppStateManager.PressTimer?.Stop();
        }

        /// <summary>
        /// 确定窗口类型
        /// </summary>
        private string DetermineWindowType()
        {
            if (AppStateManager.Locked)
            {
                return AppStateManager.CommonState ?? DEFAULT_STYLE;
            }

            // 先检查进程场景类型
            string processSceneType = GetProcessSceneType();
            if (!string.IsNullOrEmpty(processSceneType))
                return processSceneType;

            // 再检查鼠标位置类型
            string mouseLocationType = GetMouseLocationType();
            return mouseLocationType;
        }

        /// <summary>
        /// 获取鼠标位置类型
        /// </summary>
        private string GetMouseLocationType()
        {
            if (WindowHelper.IsMouseOnTaskbar())
                return TASKBAR_STYLE; // 鼠标在任务栏上
            else if (WindowHelper.IsMouseOnDesktop())
                return DESKTOP_STYLE; // 鼠标在桌面上
            else
                return DEFAULT_STYLE; // 鼠标在其他窗口上
        }

        /// <summary>
        /// 获取进程对应的场景类型
        /// </summary>
        private string GetProcessSceneType()
        {
            string result = string.Empty;
            IntPtr hwnd = WindowHelper.GetCurrentForegroundWindow(); // 先取前台窗口
            if (WindowHelper.IsIrrelevantWindow(hwnd)) // 前台是任务栏/桌面/Shortpad 自己 → 退化到鼠标位置窗口
            {
                IntPtr mouseHwnd = WindowHelper.GetMousePointWindow();
                if (!WindowHelper.IsIrrelevantWindow(mouseHwnd))
                    hwnd = mouseHwnd;
            }

            if (hwnd == IntPtr.Zero) return result;
            try
            {
                uint processId = WindowHelper.GetWindowProcessId(hwnd);
                using var process = Process.GetProcessById((int)processId);

                string processFilePath;
                try { processFilePath = process.MainModule.FileName; }
                catch { return result; }

                if (string.IsNullOrEmpty(processFilePath)) return result;

                string processFileName = Path.GetFileNameWithoutExtension(processFilePath).ToLowerInvariant();
                string normalizedCurrent = ProcessSceneIndex.NormalizeProcessPath(processFilePath);

                if (ProcessSceneIndex.IsLoaded)
                    return ProcessSceneIndex.TryMatch(processFileName, normalizedCurrent)
                        ? processFileName
                        : string.Empty;

                var dbTask = Task.Run(() =>
                {
                    try
                    {
                        var db = new ActionPageDatabase();
                        if (!db.SceneExists(processFileName)) return string.Empty;

                        var scene = db.GetSceneData(processFileName);
                        if (scene == null || scene.SceneCount <= 0) return string.Empty;

                        return string.Equals(ProcessSceneIndex.NormalizeProcessPath(scene.SceneProcess), normalizedCurrent,
                                             StringComparison.OrdinalIgnoreCase)
                            ? processFileName
                            : string.Empty;
                    }
                    catch { return string.Empty; }
                });

                if (dbTask.Wait(TimeSpan.FromMilliseconds(500)))
                    result = dbTask.Result;
            }
            catch { }
            return result;
        }

        /// <summary>
        /// 设置主窗口位置
        /// </summary>
        private void SetMainWindowPosition(MainWindow mainWindow, int conditions)
        {
            mainWindow.WindowStartupLocation = WindowStartupLocation.Manual;
            switch (conditions)
            {
                case 0: // 保持当前位置
                    break;
                case 1: // 鼠标位置
                    WindowHelper.SetWindowCenterAtMouse(mainWindow, mainWindow.GetFunctionBarCenterOffsetFromTop(), mainWindow.VisibleArea);
                    break;
                case 2: // 屏幕中心（主屏幕工作区）
                    {
                        var wa = SystemParameters.WorkArea;
                        double w = mainWindow.ActualWidth > 0 ? mainWindow.ActualWidth : mainWindow.Width;
                        double h = mainWindow.ActualHeight > 0 ? mainWindow.ActualHeight : mainWindow.Height;
                        mainWindow.Left = wa.Left + (wa.Width - w) / 2;
                        mainWindow.Top = wa.Top + (wa.Height - h) / 2;
                    }
                    break;
                case 3: // 前台窗口中心
                    {
                        bool positioned = false;
                        try
                        {
                            positioned = WindowHelper.CenterWindowOnForeground(mainWindow);
                        }
                        catch { }
                        if (!positioned) goto case 2;
                    }
                    break;
                case 4: // 上次位置
                    if (AppStateManager.Left != 0 || AppStateManager.Top != 0)
                    {
                        mainWindow.Left = AppStateManager.Left;
                        mainWindow.Top = AppStateManager.Top;
                    }
                    break;
            }
        }

        // 弹出菜单栏
        private void ShowCustomMenu(object sender, RoutedEventArgs e)
        {
            var customMenu = new CustomMenu(); // 创建新菜单
            customMenu.ShowWithAnimation(); // 使用淡入动画显示菜单栏
            customMenu.Activate(); // 激活菜单
        }

        /// <summary>
        /// 切换暂停/恢复状态。恢复时等待钩子真正启动成功后才解除暂停；
        /// 任一步失败都强制保持暂停、失效旧输入并提示，防止半初始化状态继续处理输入。
        /// </summary>
        public async void PauseShortpad(object sender, RoutedEventArgs e)
        {
            if (hookTransition) return;
            hookTransition = true;
            var toast = new ToastManager(); // 消息提醒管理器
            bool pausing = !AppStateManager.Pause;
            try
            {
                if (pausing)
                {
                    AppStateManager.Pause = true;
                    inputGate.Invalidate();
                    try { radial?.Suspend(); }
                    finally { DisposeHook(); ResetInteractionState(); }
                }
                else
                {
                    await InitializeHookAsync();
                    if (hook == null) throw new InvalidOperationException("全局输入未启动。");
                    AppStateManager.Pause = false;
                }
            }
            catch (Exception ex)
            {
                AppStateManager.Pause = true;
                inputGate.Invalidate();
                AppLog.Error("暂停或恢复全局输入失败", ex);
                if (taskbarIcon != null) taskbarIcon.IconSource = AppStateManager.TrayIcon;
                toast.Show("全局输入切换失败，请查看日志。", ToastType.Warning);
                return;
            }
            finally { hookTransition = false; }

            var toastMessage = pausing ? "Shortpad已暂停" : "Shortpad已恢复";
            taskbarIcon.IconSource = AppStateManager.TrayIcon; // 切换托盘图标
            toast.Show(toastMessage, AppStateManager.Pause ? ToastType.Common : ToastType.Success); // 弹出消息提醒
        }

        #endregion

        #region 资源释放

        // 退出应用释放资源
        protected override void OnExit(ExitEventArgs e)
        {
            ThemePreference.Dispose();
            // 每一步独立容错：退出阶段任一步抛异常都不应让后续清理被跳过，
            // 否则会残留全局钩子或后台服务。
            SafeCleanup("释放托盘图标", DisposeTaskbarIcon);
            SafeCleanup("释放轮盘", () => radial?.Dispose());
            SafeCleanup("释放全局钩子", DisposeHook);

            // 再卸载扩展宿主
            SafeCleanup("卸载扩展宿主", () => ActionManager.SharedModuleLoader.UnloadAll());

            // 使用统计
            SafeCleanup("保存使用统计", SaveSessionUsageTime);

            // 最后关 MCP
            SafeCleanup("关闭 MCP 服务", () =>
            {
                var stopTask = Task.Run(async () => await McpServerManager.Instance.StopAsync());
                stopTask.Wait(TimeSpan.FromSeconds(3));
            });

            SafeCleanup("释放应用状态", AppStateManager.Dispose);
            SafeCleanup("关闭文件导入管道", () => _fileImportPipe?.Dispose());
            SafeCleanup("释放单实例互斥锁", SingleInstanceManager.ReleaseMutex);

            AppLog.Info("程序退出");
            base.OnExit(e);
        }

        /// <summary>
        /// 执行单个退出清理步骤，失败时记录日志但不影响其余步骤
        /// </summary>
        private static void SafeCleanup(string step, Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                AppLog.Error($"退出清理失败：{step}", ex);
            }
        }

        /// <summary>
        /// 累计本次会话的使用时长
        /// </summary>
        private void SaveSessionUsageTime()
        {
            AppStateManager.Timer.Stop();
            AppStateManager.Timer.Tick -= Timer_Tick;
            QueueUsageSave(Math.Max(0, (DateTime.Now - AppStateManager.RecordedTime).TotalSeconds));
            usageWrite.GetAwaiter().GetResult();
            if (unsavedUsageSeconds > 0)
                throw new IOException("使用时长未能保存。");
        }

        // 释放托盘图标绑定的事件
        private void DisposeTaskbarIcon()
        {
            // 启动早期失败时 taskbarIcon 可能从未创建，与 DisposeHook 保持一致做空判断
            if (taskbarIcon != null)
            {
                taskbarIcon.TrayLeftMouseDown -= ShowMainWindow; // 移除左键单击弹出功能面板事件
                taskbarIcon.TrayRightMouseDown -= ShowCustomMenu; // 移除右键单击弹出菜单栏事件
                taskbarIcon.TrayMouseDoubleClick -= PauseShortpad; // 移除双击暂停Shortpad事件
                taskbarIcon.Dispose(); // 释放托盘图标
                taskbarIcon = null; // 清空托盘图标
            }

            if (_trayIconChangedHandler != null)
            {
                AppStateManager.TrayIconChanged -= _trayIconChangedHandler; // 解绑托盘图标事件
                _trayIconChangedHandler = null;
            }
        }

        // 释放钩子绑定的事件
        private void DisposeHook()
        {
            inputQueue?.Stop();
            inputQueue = null;
            if (hook != null)
            {
                hook.MouseMoved -= OrderedMouseMoved;
                hook.MouseDragged -= OrderedMouseMoved;
                hook.MousePressed -= OrderedMousePressed;
                hook.MouseReleased -= OrderedMouseReleased;
                hook.KeyReleased -= OrderedKeyReleased;
                hook.KeyPressed -= OrderedKeyPressed;
                hook.Dispose(); // 释放钩子
                hook = null; // 清空钩子
                lock (_downKeysGate) _downKeys.Clear();
                radialOwnedButtons.Clear();
                panelOwnedButtons.Clear();
            }
        }

        #endregion
    }
}
