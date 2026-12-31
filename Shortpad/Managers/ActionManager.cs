using Shortpad.Contracts.Launching;
using Shortpad.Windows.MainWindows;
using Shortpad.Windows.ToolWindows;
using Shortpad.Managers.Platform;
using Shortpad.Contracts.Models;
using Shortpad.Services.Actions;
using Shortpad.Contracts.Plugins;
using Shortpad.Platform.Windows;
using Shortpad.Platform.Text;
using System.Threading.Tasks;
using Shortpad.Database.Core;
using Shortpad.Managers;
using Shortpad.Plugins;
using Shortpad.Models;
using Shortpad.Helpers.Common;
using System.Windows;
using System.IO;
using System;

namespace Shortpad.Managers
{
    /// <summary>
    /// 动作执行的编排层。负责分发任务、UI交互，不包含底层的进程启动逻辑。
    /// </summary>
    public class ActionManager
    {
        private readonly IActionLauncher _launcher;

        // 将 ModuleLoader 设为全局共享单例，确保 _hosts 字典不会丢失，防止重复启动宿主进程
        public static ModuleLoader SharedModuleLoader { get; } = new ModuleLoader();

        public ActionManager() : this(new ProcessActionLauncher(), SharedModuleLoader)
        {
        }

        public ActionManager(IActionLauncher launcher, ModuleLoader moduleLoader)
        {
            _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
            _moduleLoader = moduleLoader ?? throw new ArgumentNullException(nameof(moduleLoader));
        }

        private readonly ModuleLoader _moduleLoader;
        private static readonly object SequenceLock = new();
        private static readonly Dictionary<string, CancellationTokenSource> RunningSequences = new(StringComparer.Ordinal);

        public void ShowToast(string message, ToastType type)
        {
            new ToastManager().Show(message, type);
        }

        public async Task DoActionFromUiAsync(ButtonData data, string tableName, ForegroundWindowIdentity? originalWindow = null, TextPasteTarget? pasteTarget = null)
        {
            try { await DoActionAsync(data, tableName, originalWindow, pasteTarget); }
            catch (ActionLaunchException ex) { ShowToast(ex.Message, ToastType.Error); }
            catch (Exception ex)
            {
                AppLog.Warn("界面动作执行失败：" + ex.GetType().Name);
                ShowToast("动作执行失败，请检查动作配置。", ToastType.Error);
            }
        }

        private sealed class ActionLaunchException(string message) : Exception(message) { }

        private static IReadOnlyList<FileTarget> ReadFileTargets(string? location)
        {
            if (!FileTargets.TryDecode(location, out var targets) || targets.Count == 0)
                throw new FormatException("文件目标为空或格式无效。");
            return targets;
        }

        /// <summary>
        /// 执行动作
        /// </summary>
        public async Task DoActionAsync(ButtonData data, string tableName, ForegroundWindowIdentity? originalWindow = null, TextPasteTarget? pasteTarget = null, bool literalFileTargets = false)
        {
            int buttonId = data.ButtonID;
            string actionUid = data.ActionUid;
            bool countUsage = true;
            ActivityLog.ActionTriggered(data);
            try
            {
                switch (data.ActionType)
                {
                    case ActionType.OpenFile:
                        ActionLaunchException? launchFailure = null;
                        foreach (var target in ReadFileTargets(data.Location))
                        {
                            try { await RunLauncherAsync(ToLaunchRequest(data, LaunchKind.OpenFile) with
                            {
                                Location = target.Path, Arguments = target.Arguments, WorkingDirectory = target.WorkingDirectory,
                                LiteralLocation = literalFileTargets
                            }); }
                            catch (ActionLaunchException ex) { launchFailure ??= ex; }
                        }
                        if (launchFailure != null) throw launchFailure;
                        break;
                    case ActionType.OpenWebsite:
                        await RunLauncherAsync(ToLaunchRequest(data, LaunchKind.OpenWebsite));
                        break;
                    case ActionType.OpenUwpApp:
                        await RunLauncherAsync(ToLaunchRequest(data, LaunchKind.OpenUwpApp));
                        break;
                    case ActionType.OpenUri:
                        await RunLauncherAsync(ToLaunchRequest(data, LaunchKind.OpenUri));
                        break;
                    case ActionType.LoadPlugin:
                        if (!await LoadPluginAsync(data, target: originalWindow, captureTarget: originalWindow is null))
                        {
                            countUsage = false;
                            ActivityLog.ActionFailed(data.ActionType, "插件启动未成功");
                        }
                        break;
                    case ActionType.OpenActionPage:
                        OpenActionPage(data);
                        break;
                    case ActionType.ExecuteCommand:
                        try { await CommandActionRunner.RunAsync(data); }
                        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { countUsage = false; AppLog.Info("用户取消管理员运行"); ShowToast("已取消管理员运行。", ToastType.Common); }
                        catch (Exception ex) { countUsage = false; ActivityLog.ActionFailed(data.ActionType, ex.GetType().Name); ShowToast("命令启动失败：" + ex.Message, ToastType.Error); }
                        break;
                    case ActionType.TextSnippet:
                        if (!await TextSnippetAction.RunAsync(data, originalWindow, pasteTarget))
                        {
                            countUsage = false;
                            ActivityLog.ActionFailed(data.ActionType, "文本操作未成功");
                            ShowToast("无法粘贴文本，请先聚焦目标输入框后重试。", ToastType.Warning);
                        }
                        break;
                    case ActionType.ActionSequence:
                        countUsage = await RunSequenceAsync(data, originalWindow, pasteTarget);
                        break;
                    default:
                        countUsage = false;
                        ActivityLog.ActionFailed(data.ActionType, "未知类型");
                        ShowToast($"未知的动作类型：{data.ActionType}", ToastType.Error);
                        break;
                }
            }
            catch (Exception ex)
            {
                countUsage = false;
                ActivityLog.ActionFailed(data.ActionType, ex.GetType().Name);
                throw;
            }
            finally
            {
                // 在后台线程异步更新使用次数，不阻塞 UI
                if (countUsage) _ = Task.Run(() =>
                {
                    try
                    {
                        var db = new ButtonDatabase();
                        db.IncreaseActionUsedTimes(buttonId, tableName, actionUid);
                    }
                    catch (Exception ex) { AppLog.Warn("更新动作使用次数失败：" + ex.GetType().Name); }
                });
            }
        }

        private async Task<bool> RunSequenceAsync(ButtonData data, ForegroundWindowIdentity? originalWindow, TextPasteTarget? pasteTarget)
        {
            if (string.IsNullOrWhiteSpace(data.ActionUid)) { ShowToast("组合动作缺少有效标识。", ToastType.Error); return false; }
            CancellationTokenSource source;
            lock (SequenceLock)
            {
                if (RunningSequences.TryGetValue(data.ActionUid, out var running)) { running.Cancel(); return false; }
                RunningSequences[data.ActionUid] = source = new();
            }
            pasteTarget ??= WindowsTextPaste.Capture();
            SequenceProgressWindow? progress = null;
            SequenceStepUpdate? failure = null;
            SequenceStepUpdate? latest = null;
            using var showDelay = new CancellationTokenSource();
            Task showProgress = Task.CompletedTask;
            string finalStatus = "failed";
            try
            {
                var dispatcher = Application.Current?.Dispatcher;
                if (data.Data2 == "progress" && dispatcher != null)
                {
                    async Task ShowDelayedAsync()
                    {
                        try
                        {
                            await Task.Delay(500, showDelay.Token);
                            await dispatcher.InvokeAsync(() =>
                            {
                                if (showDelay.IsCancellationRequested) return;
                                progress = new SequenceProgressWindow(data.Title ?? "组合动作", source);
                                progress.Show();
                                if (latest != null) progress.Update(latest);
                            });
                        }
                        catch (OperationCanceledException) when (showDelay.IsCancellationRequested) { }
                    }
                    showProgress = ShowDelayedAsync();
                }
                var target = originalWindow ?? ForegroundWindow.Capture();
                List<(ButtonData Data, string TableName)>? indexedSnapshot = null;
                ActionIdentityIndex? index = null;
                var runner = new ActionSequenceRunner(id =>
                {
                    var snapshot = Services.Search.WindowsSearchService.GetActionSnapshot(source.Token);
                    if (!ReferenceEquals(snapshot, indexedSnapshot))
                    {
                        index = new ActionIdentityIndex(snapshot);
                        indexedSnapshot = snapshot;
                    }
                    if (index?.Find(id) is not { } location) return null;
                    var current = new ButtonDatabase().GetButtonDataByID(location.ButtonId, location.Table);
                    return current?.ActionUid == id ? new(current, location.Table) : null;
                }, (child, token) => ExecuteSequenceChildAsync(child, token, target, pasteTarget), update =>
                {
                    latest = update;
                    if (update.State == SequenceStepState.Failed) failure = update;
                    if (progress != null && dispatcher != null)
                        dispatcher.BeginInvoke(() => progress.Update(update));
                });
                bool ok = await Task.Run(() => runner.RunAsync(data, source.Token), source.Token);
                finalStatus = ok ? "completed" : "failed";
                if (!ok && progress == null && data.Data1 != "silent")
                    ShowToast(failure is null ? "组合动作已停止，请检查动作和权限。" :
                        $"组合动作已停止 · 步骤 {failure.Number} · {failure.Title}\n{failure.Reason}", ToastType.Warning);
            }
            catch (OperationCanceledException) { finalStatus = "cancelled"; ShowToast("组合动作已取消。", ToastType.Common); }
            catch (Exception ex)
            {
                AppLog.Warn("组合动作失败：" + ex.GetType().Name);
                if (data.Data1 != "silent") ShowToast("组合动作执行请求失败。", ToastType.Error);
            }
            finally
            {
                showDelay.Cancel();
                await showProgress;
                if (progress != null && Application.Current?.Dispatcher is { } dispatcher)
                    await dispatcher.InvokeAsync(() => progress.Finish(finalStatus, failure));
                lock (SequenceLock) { RunningSequences.Remove(data.ActionUid); source.Dispose(); }
            }
            return finalStatus == "completed";
        }

        private async Task<bool> ExecuteSequenceChildAsync(SequenceAction child, CancellationToken token,
            ForegroundWindowIdentity? originalWindow, TextPasteTarget? pasteTarget, bool literalFileTargets = false)
        {
            token.ThrowIfCancellationRequested();
            ActivityLog.ActionTriggered(child.Data);
            try
            {
                bool result = await ExecuteSequenceChildCoreAsync(child, token, originalWindow, pasteTarget, literalFileTargets);
                if (!result) ActivityLog.ActionFailed(child.Data.ActionType, "组合子动作未成功");
                return result;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                ActivityLog.ActionFailed(child.Data.ActionType, ex.GetType().Name);
                throw;
            }
        }

        internal async Task<bool> RunAuthorizedSequenceAsync(ButtonData root, Func<bool> authorized,
            Func<SequenceAction, bool> canRun, Action<SequenceStepUpdate> report, CancellationToken token)
        {
            var snapshot = Services.Search.WindowsSearchService.GetActionSnapshot(token);
            var index = new ActionIdentityIndex(snapshot);
            SequenceAction? Resolve(string uid)
            {
                token.ThrowIfCancellationRequested();
                if (index.Find(uid) is not { } location) return null;
                var data = new ButtonDatabase().GetButtonDataByID(location.ButtonId, location.Table);
                return data?.ActionUid == uid ? new(data, location.Table) : null;
            }
            return await AuthorizedSequenceRunner.RunAsync(root, Resolve, authorized, canRun,
                (child, ct) => ExecuteSequenceChildAsync(child, ct, null, null, literalFileTargets: true), report, token);
        }

        private async Task<bool> ExecuteSequenceChildCoreAsync(SequenceAction child, CancellationToken token,
            ForegroundWindowIdentity? originalWindow, TextPasteTarget? pasteTarget, bool literalFileTargets)
        {
            token.ThrowIfCancellationRequested();
            var data = child.Data;
            switch (data.ActionType)
            {
                case ActionType.OpenFile:
                    foreach (var target in ReadFileTargets(data.Location))
                    {
                        token.ThrowIfCancellationRequested();
                        var result = await _launcher.LaunchAsync(ToLaunchRequest(data, LaunchKind.OpenFile) with
                        { Location = target.Path, Arguments = target.Arguments, WorkingDirectory = target.WorkingDirectory,
                            LiteralLocation = literalFileTargets }, token);
                        if (!result.Success) return false;
                    }
                    return true;
                case ActionType.OpenWebsite:
                case ActionType.OpenUwpApp:
                case ActionType.OpenUri:
                    var kind = data.ActionType == ActionType.OpenWebsite ? LaunchKind.OpenWebsite :
                        data.ActionType == ActionType.OpenUwpApp ? LaunchKind.OpenUwpApp : LaunchKind.OpenUri;
                    return (await _launcher.LaunchAsync(ToLaunchRequest(data, kind), token)).Success;
                case ActionType.ExecuteCommand:
                    await CommandActionRunner.RunAsync(data);
                    return true;
                case ActionType.TextSnippet:
                    return await TextSnippetAction.RunAsync(data, originalWindow, pasteTarget);
                case ActionType.LoadPlugin:
                    return File.Exists(data.Location) && await LoadPluginAsync(data, token, originalWindow, captureTarget: false);
                case ActionType.OpenActionPage:
                    if (Application.Current?.Dispatcher is not { } dispatcher) return false;
                    return await dispatcher.InvokeAsync(() =>
                    {
                        if (AppStateManager.MainWindowInstance == null || !int.TryParse(data.Data2, out _)) return false;
                        OpenActionPage(data);
                        return true;
                    }).Task;
                default: return false;
            }
        }

        private async Task RunLauncherAsync(LaunchRequest req)
        {
            var result = await _launcher.LaunchAsync(req);
            if (!result.Success)
            {
                ActivityLog.ActionFailed(req.Kind switch
                {
                    LaunchKind.OpenFile => ActionType.OpenFile,
                    LaunchKind.OpenWebsite => ActionType.OpenWebsite,
                    LaunchKind.OpenUwpApp => ActionType.OpenUwpApp,
                    _ => ActionType.OpenUri
                }, "启动请求失败");
                throw new ActionLaunchException($"打开失败：{result.ErrorMessage}");
            }
        }

        /// <summary>
        /// ButtonData 映射为窄契约，集中在这一处
        /// </summary>
        private static LaunchRequest ToLaunchRequest(ButtonData data, LaunchKind kind)
        {
            return new LaunchRequest
            {
                Kind = kind,
                Location = data.Location ?? string.Empty,
                WebsiteMode = int.TryParse(data.Data1, out var mode) ? mode : 0,
                BrowserPath = kind == LaunchKind.OpenWebsite ? data.Data2 : null,
                RunAsAdmin = string.Equals(data.Data1, "True", StringComparison.OrdinalIgnoreCase),
                WindowStyle = int.TryParse(data.Data3, out var ws)
                    ? (WindowShowStyle)ws
                    : WindowShowStyle.Normal,
                TryActivateExistingWindow = string.Equals(data.Data2, "true", StringComparison.OrdinalIgnoreCase)
            };
        }

        // 将 LoadPlugin 改为异步执行
        private async Task<bool> LoadPluginAsync(ButtonData data, CancellationToken token = default,
            ForegroundWindowIdentity? target = null, bool captureTarget = true)
        {
            string dllPath = data.Location;
            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
            {
                ShowToast($"扩展文件不存在: {dllPath}", ToastType.Error);
                return false;
            }
            PluginActionInvocation? invocation = null;
            if (!string.IsNullOrWhiteSpace(data.Data1))
            {
                if (captureTarget) target = ForegroundWindow.Capture();
                invocation = new(data.Data1, data.Data2, target is null ? null :
                    new PluginWindowTarget(target.Handle, target.ProcessId, target.ProcessStartUtcTicks));
            }
            if (invocation is null) return await Task.Run(() => _moduleLoader.TryLoadModule(dllPath), token);

            // Combination steps already have a cancellation source; standalone opt-in plugin
            // actions display the existing non-activating progress window with their own token.
            using var source = CancellationTokenSource.CreateLinkedTokenSource(token);
            var dispatcher = !token.CanBeCanceled ? Application.Current?.Dispatcher : null;
            SequenceProgressWindow? progress = null;
            int finished = 0;
            void Started(PluginActionDefinition definition)
            {
                if (dispatcher is null || dispatcher.HasShutdownStarted) return;
                dispatcher.BeginInvoke(() =>
                {
                    if (Volatile.Read(ref finished) != 0) return;
                    progress = new SequenceProgressWindow(data.Title ?? definition.Name, source);
                    progress.ConfigurePluginExecution(definition.ExecutionKind == PluginActionExecutionKind.Cancellable);
                    progress.Show();
                });
            }
            try
            {
                return await Task.Run(() => _moduleLoader.TryLoadModule(dllPath, invocation, source.Token, Started), token);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && source.IsCancellationRequested)
            { return false; } // standalone confirmed cancellation; ModuleLoader reported the outcome
            finally
            {
                Interlocked.Exchange(ref finished, 1);
                if (dispatcher is not null && !dispatcher.HasShutdownStarted)
                    await dispatcher.InvokeAsync(() => { if (progress?.IsLoaded == true) progress.Close(); });
            }
        }

        private void OpenActionPage(ButtonData data)
        {
            var mainWindow = AppStateManager.MainWindowInstance;
            if (mainWindow == null || !int.TryParse(data.Data2, out _)) return;

            if (data.Data1 != MainWindowViewModel.GlobalTable)
                AppStateManager.CommonState = data.Data1;

            mainWindow.ShowWindowSilently();
            mainWindow.OpenActionPage(data);
        }

        /// <summary>
        /// 使用默认浏览器打开网址（供外部调用）
        /// </summary>
        public void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return;

            _ = _launcher.LaunchAsync(new LaunchRequest
            {
                Kind = LaunchKind.OpenWebsite,
                Location = url,
                WebsiteMode = 0 // 0 = 默认浏览器
            });
        }

    }
}
