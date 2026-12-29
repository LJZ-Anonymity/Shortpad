using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using Shortpad.Contracts.Plugins;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using System.Threading.Channels;
using System.Runtime.Loader;
using System.Reflection;
using System.Text.Json;
using System.IO.Pipes;
using System.Windows;
using System.Text;
using System.IO;

namespace Shortpad.PluginHost;

internal static class Program
{
    private static readonly TimeSpan ConnectionWaitTimeout = TimeSpan.FromSeconds(15); // 链接超时时长

    private const string LocalErrorTypeLoad = "ERR_TYPE_LOAD";
    private const string LocalErrorNoImpl = "ERR_NO_IMPLEMENTATION";
    private const string LocalErrorInstantiation = "ERR_INSTANTIATION";
    private const string LocalErrorLoadFailed = "ERR_LOAD_FAILED";
    private const string LocalErrorModuleNotFound = "ERR_MODULE_NOT_FOUND";
    private const string LocalErrorPathOutsideRoot = "ERR_PATH_OUTSIDE_ROOT";
    private const string LocalErrorRootMissing = "ERR_EXTENSION_ROOT_MISSING";

    [STAThread]
    public static int Main(string[] args)
    {
        HostLog.Init();
        HostLog.Write("=== PluginHost 启动 ===");

        if (args.Length < 4)
        {
            HostLog.Write("参数不足，用法: PluginHost <modulePath> <pipeName> <pluginRoot> <pluginDataRoot>");
            return 1;
        }

        string? verifiedHash = null;
        string? verifiedId = null;
        if (args.Length != 4)
        {
            if (args.Length != 7 || args[4] != "--verified-sha256" ||
                !HostProtocol.IsValidPluginId(args[6]))
                return 1;
            verifiedHash = args[5];
            verifiedId = args[6];
        }

        string modulePath = args[0];
        string pipeName = args[1];
        string pluginRootArg = args[2];
        string pluginDataRootArg = args[3];

        HostLog.Write($"目标模块路径: {modulePath}");
        HostLog.Write($"管道名称: {pipeName}");
        HostLog.Write($"插件根目录参数: {pluginRootArg}");
        HostLog.Write($"插件数据根目录参数: {pluginDataRootArg}");

        if (!TryValidateAbsoluteDirectoryArg(pluginRootArg, "插件根目录", out string pluginRoot, out string rootErr))
        {
            HostLog.Write($"[参数非法] {rootErr}");
            return 1;
        }

        if (!TryValidateAbsoluteDirectoryArg(pluginDataRootArg, "插件数据根目录", out string pluginDataRoot, out string dataRootErr))
        {
            HostLog.Write($"[参数非法] {dataRootErr}");
            return 1;
        }

#if DEBUG
        string? overrideRoot = Environment.GetEnvironmentVariable("SHORTPAD_PLUGIN_ROOT")
            ?? Environment.GetEnvironmentVariable("SHORTPAD_EXTENSION_ROOT");
        if (!string.IsNullOrWhiteSpace(overrideRoot))
        {
            if (!TryValidateAbsoluteDirectoryArg(overrideRoot, "DEBUG 环境变量插件根目录", out pluginRoot, out string dbgErr))
            {
                HostLog.Write($"[DEBUG 环境变量非法] {dbgErr}");
                return 1;
            }
            HostLog.Write($"[DEBUG] 使用环境变量覆盖插件根目录: {pluginRoot}");
        }
#endif

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            HostLog.Write($"[致命异常] Unhandled exception: {e.ExceptionObject}");
            Environment.Exit(1);
        };

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        // 连接建立前的 toast 缓存；由 PluginHostContext 负责路由
        var pendingToasts = new ConcurrentQueue<ToastEvent>();

        // 加载模块
        HostLog.Write("正在加载模块...");
        var loadResult = app.Dispatcher.Invoke(() => LoadModule(modulePath, pluginRoot, verifiedHash, verifiedId));
        if (!loadResult.Ok || loadResult.Module is null)
        {
            HostLog.Write($"[加载失败] code={loadResult.ErrorCode}, {loadResult.Error}");
            return 2;
        }

        var ext = loadResult.Module;
        HostLog.Write($"模块加载成功：Id={ext.Id}, Version={ext.Version}");

        // 创建 context（含数据目录）+ 预留 toast 路由
        IPluginHostContext context;
        try
        {
            context = CreatePluginContext(ext, pluginDataRoot, pendingToasts);
        }
        catch (Exception ex)
        {
            HostLog.Write($"[创建扩展 context 失败] {ex}");
            return 2;
        }

        var exitCodeTcs = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        Task.Run(async () =>
        {
            int code;
            try
            {
                code = await RunCommandLoopAsync(app, ext, context, pipeName, pendingToasts);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                HostLog.Write("主程序断开了连接，通信循环结束。");
                code = 0;
            }
            catch (Exception ex)
            {
                HostLog.Write($"[通信循环异常] {ex}");
                code = 3;
            }

            exitCodeTcs.TrySetResult(code);
            try { await app.Dispatcher.InvokeAsync(() => app.Shutdown()); } catch { }
        });

        app.Run();

        int exitCode = exitCodeTcs.Task.IsCompletedSuccessfully ? exitCodeTcs.Task.Result : 0;
        HostLog.Write($"=== PluginHost 退出，ExitCode: {exitCode} ===");
        return exitCode;
    }

    private static bool TryValidateAbsoluteDirectoryArg(
    string rawPath,
    string label,
    out string fullPath,
    out string error)
    {
        fullPath = string.Empty;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(rawPath) || !Path.IsPathRooted(rawPath))
        {
            error = $"{label}必须是绝对路径: '{rawPath}'";
            return false;
        }

        try
        {
            fullPath = Path.GetFullPath(rawPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.IsNullOrEmpty(fullPath))
            {
                error = $"{label}归一化后为空: '{rawPath}'";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = $"{label}路径解析失败: {ex.Message}";
            return false;
        }
    }

    private static ModuleLoadResult LoadModule(string modulePath, string pluginRoot, string? verifiedHash, string? verifiedId)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(modulePath) || !Path.IsPathRooted(modulePath))
            {
                string detail = $"模块路径必须是绝对路径: '{modulePath}'";
                HostLog.Write($"[加载失败] {detail}");
                return new ModuleLoadResult(false, detail, null, LocalErrorPathOutsideRoot);
            }

            string fullPath = Path.GetFullPath(modulePath);
            if (!File.Exists(fullPath))
            {
                HostLog.Write($"[加载失败] 文件不存在: {fullPath}");
                return new ModuleLoadResult(false, $"Module file not found: {fullPath}",
                    null, LocalErrorModuleNotFound);
            }

            if (!Directory.Exists(pluginRoot))
            {
                string detail = $"插件根目录不存在: {pluginRoot}";
                HostLog.Write($"[加载失败] {detail}");
                return new ModuleLoadResult(false, detail, null, LocalErrorRootMissing);
            }

            if (!IsPathUnderRoot(fullPath, pluginRoot, out string pathError))
            {
                HostLog.Write($"[加载失败] {pathError}");
                return new ModuleLoadResult(false, pathError, null, LocalErrorPathOutsideRoot);
            }

            VerifiedPluginLoadContext? verifiedContext = verifiedHash is null ? null : new();
            var image = verifiedContext is null ? null :
                VerifiedPluginImage.Read(fullPath, verifiedHash!, verifiedContext.CanResolve);
            if (image is not null && (image.PluginId is null || !string.Equals(image.PluginId, verifiedId, StringComparison.Ordinal)))
                return new ModuleLoadResult(false, "插件元数据身份与授权不匹配。", null, LocalErrorLoadFailed);
            var alc = (AssemblyLoadContext?)verifiedContext ?? CreateLoadContext(fullPath);

            Assembly asm;
            try
            {
                if (image is null) asm = alc.LoadFromAssemblyPath(fullPath);
                else
                {
                    using var stream = image.OpenRead();
                    asm = alc.LoadFromStream(stream);
                }
            }
            catch (ReflectionTypeLoadException rtle)
            {
                string details = DescribeLoaderExceptions(rtle);
                HostLog.Write($"[加载失败] ReflectionTypeLoadException: {details}");
                return new ModuleLoadResult(false, $"类型加载失败：{details}", null, LocalErrorTypeLoad);
            }

            HostLog.Write($"成功加载 DLL: {asm.FullName}");

            Type? moduleType;
            try
            {
                moduleType = asm.GetTypes().FirstOrDefault(t =>
                    t.IsClass && !t.IsAbstract && typeof(IPluginModule).IsAssignableFrom(t));
            }
            catch (ReflectionTypeLoadException rtle)
            {
                string details = DescribeLoaderExceptions(rtle);
                HostLog.Write($"[加载失败] GetTypes 抛出 ReflectionTypeLoadException: {details}");
                return new ModuleLoadResult(false, $"类型加载失败：{details}", null, LocalErrorTypeLoad);
            }

            if (moduleType is null)
                return new ModuleLoadResult(false, "未找到 IPluginModule 实现。", null, LocalErrorNoImpl);

            IPluginModule? ext;
            try
            {
                ext = Activator.CreateInstance(moduleType) as IPluginModule;
            }
            catch (Exception ex)
            {
                string detail = ex.InnerException?.Message ?? ex.Message;
                HostLog.Write($"[加载失败] 实例化 {moduleType.FullName} 抛出: {detail}");
                return new ModuleLoadResult(false, $"无法实例化插件模块：{detail}",
                    null, LocalErrorInstantiation);
            }

            if (ext is null)
                return new ModuleLoadResult(false, "无法实例化插件模块（或未实现 IPluginModule）。",
                    null, LocalErrorInstantiation);

            // Id 校验（统一使用 HostProtocol.IsValidPluginId）
            string? id = ext.Id;
            if (!HostProtocol.IsValidPluginId(id))
            {
                string detail = $"插件 Id 非法: '{id}'";
                HostLog.Write($"[加载失败] {detail}");
                return new ModuleLoadResult(false, detail, null, HostProtocol.ErrorInvalidPluginId);
            }

            if (verifiedId is not null && !string.Equals(id, verifiedId, StringComparison.Ordinal))
                return new ModuleLoadResult(false, "插件身份与授权不匹配。", null, LocalErrorLoadFailed);

            // 最低宿主 API 版本校验
            int minApi;
            try { minApi = ext.MinHostApiVersion; }
            catch (Exception ex)
            {
                string detail = $"读取 MinHostApiVersion 抛出: {ex.Message}";
                HostLog.Write($"[加载失败] {detail}");
                return new ModuleLoadResult(false, detail, null, LocalErrorLoadFailed);
            }

            if (minApi > HostProtocol.Version)
            {
                string detail =
                    $"扩展要求宿主 API >= {minApi}，当前宿主 API = {HostProtocol.Version}";
                HostLog.Write($"[加载失败] {detail}");
                return new ModuleLoadResult(false, detail, null, HostProtocol.ErrorHostApiTooOld);
            }

            return new ModuleLoadResult(true, null, ext, null);
        }
        catch (Exception ex)
        {
            HostLog.Write($"[加载失败] 未预期异常: {ex}");
            return new ModuleLoadResult(false, ex.ToString(), null, LocalErrorLoadFailed);
        }
    }

    // ── context 创建 ────────────────────────────────────────────────

    private static PluginHostContext CreatePluginContext(
        IPluginModule ext, string pluginDataRoot, ConcurrentQueue<ToastEvent> pendingToasts)
    {
        string dataDir = HostProtocol.GetPluginDataDirectory(pluginDataRoot, ext.Id);
        Directory.CreateDirectory(dataDir);
        HostLog.Write($"插件数据目录: {dataDir}");
        return new PluginHostContext(ext.Id, dataDir, pendingToasts);
    }

    // ── 通信主循环 ─────────────────────────────────────────────────

    private static async Task<int> RunCommandLoopAsync(
        Application app,
        IPluginModule ext,
        IPluginHostContext context,
        string pipeName,
        ConcurrentQueue<ToastEvent> pendingToasts)
    {
        var lifecycle = new PluginLifecycle(ext, context);
        using var server = CreateNamedPipeServer(pipeName);

        using (var cts = new CancellationTokenSource(ConnectionWaitTimeout))
        {
            try
            {
                await server.WaitForConnectionAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                HostLog.Write($"等待主程序连接超时（{ConnectionWaitTimeout.TotalSeconds:F0} 秒）");
                return 3;
            }
        }
        HostLog.Write("命名管道已连接。");

        using var reader = new StreamReader(server, Encoding.UTF8);
        var writer = new StreamWriter(server, new UTF8Encoding(false)) { AutoFlush = true };

        var outbox = Channel.CreateUnbounded<HostEnvelope>(
            new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

        Task writerTask = Task.Run(async () =>
        {
            try
            {
                await foreach (var envelope in outbox.Reader.ReadAllAsync().ConfigureAwait(false))
                {
                    try
                    {
                        string line = JsonSerializer.Serialize(envelope);
                        await writer.WriteLineAsync(line).ConfigureAwait(false);
                    }
                    catch { break; }
                }
            }
            catch { }
        });

        if (context is PluginHostContext ctx)
        {
            ctx.AttachOutbox(outbox.Writer);
            while (pendingToasts.TryDequeue(out var cached))
            {
                ctx.EnqueueOrSendToast(cached);
            }
        }
        else
        {
            while (pendingToasts.TryDequeue(out var cached))
            {
                outbox.Writer.TryWrite(MakeEvent("toast", cached));
            }
        }

        ActionControl? activeAction = null;
        Task? activeActionTask = null;

        async Task<HostResult> DispatchAsync(HostEnvelope request, ActionControl? control = null)
        {
            try
            {
                var innerTask = await app.Dispatcher.InvokeAsync(() =>
                    ExecuteCommandAsync(ext, context, lifecycle, request, control)).Task.ConfigureAwait(false);
                return await innerTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                HostLog.Write($"[派发失败] Type={request.Type}: {ex}");
                return new HostResult(false, request.Type == "plugin-action" ? "插件动作执行失败。" : ex.ToString(),
                    HostProtocol.ErrorUnknownCommand);
            }
        }

        async Task DispatchActionAsync(HostEnvelope request, ActionControl control)
        {
            HostResult result;
            try { result = await DispatchAsync(request, control).ConfigureAwait(false); }
            finally { await control.CompleteAsync().ConfigureAwait(false); }
            outbox.Writer.TryWrite(MakeResponse(request.RequestId, result));
        }

        async Task SendCancelResponseAsync(HostEnvelope request, ActionControl control)
        {
            bool accepted = await control.RequestCancelAsync().ConfigureAwait(false);
            outbox.Writer.TryWrite(MakeResponse(request.RequestId, accepted
                ? new HostResult(true)
                : new HostResult(false, "动作不可取消、已结束或已请求取消。", HostProtocol.ErrorCancelUnavailable)));
        }

        try
        {
            while (server.IsConnected)
            {
                string? line;
                try
                {
                    line = await reader.ReadLineAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    HostLog.Write("读取管道时连接断开。");
                    break;
                }

                if (line == null)
                {
                    HostLog.Write("主程序关闭了管道，通信循环退出。");
                    break;
                }

                if (string.IsNullOrWhiteSpace(line)) continue;

                HostEnvelope? envelope = null;
                try
                {
                    envelope = JsonSerializer.Deserialize<HostEnvelope>(line);
                }
                catch (JsonException ex)
                {
                    HostLog.Write($"[反序列化失败] {ex.Message}; raw={Truncate(line, 200)}");
                }

                if (envelope == null)
                {
                    string reqId = TryExtractRequestId(line) ?? string.Empty;
                    outbox.Writer.TryWrite(MakeResponse(reqId, new HostResult(
                        false, "invalid envelope", HostProtocol.ErrorInvalidEnvelope)));
                    continue;
                }

                if (envelope.Kind != MessageKind.Request)
                {
                    HostLog.Write($"[忽略] 非 Request 消息: Kind={envelope.Kind}, Type={envelope.Type}");
                    continue;
                }

                HostLog.Write($"收到命令: Type={envelope.Type}, RequestId={envelope.RequestId}");

                // Only the control message can bypass an in-flight named action. All other
                // business requests remain serialized, including settings, menus and shutdown.
                if (activeAction is { IsCompleted: false } running)
                {
                    if (envelope.RequestId == running.RequestId)
                    {
                        HostLog.Write("忽略重复的运行中 RequestId。");
                        continue;
                    }
                    if (envelope.Type == "cancel-operation")
                    {
                        string? target = envelope.Payload is { ValueKind: JsonValueKind.String } payload ? payload.GetString() : null;
                        if (target == running.RequestId)
                            _ = SendCancelResponseAsync(envelope, running);
                        else
                            outbox.Writer.TryWrite(MakeResponse(envelope.RequestId,
                                new HostResult(false, "取消目标不存在。", HostProtocol.ErrorCancelUnavailable)));
                    }
                    else
                        outbox.Writer.TryWrite(MakeResponse(envelope.RequestId,
                            new HostResult(false, "插件动作执行中。", HostProtocol.ErrorBusy)));
                    continue;
                }
                if (envelope.Type == "cancel-operation")
                {
                    outbox.Writer.TryWrite(MakeResponse(envelope.RequestId,
                        new HostResult(false, "取消目标不存在。", HostProtocol.ErrorCancelUnavailable)));
                    continue;
                }
                if (envelope.Type == "plugin-action")
                {
                    activeAction = new ActionControl(envelope.RequestId);
                    activeActionTask = DispatchActionAsync(envelope, activeAction);
                    continue;
                }

                var result = await DispatchAsync(envelope).ConfigureAwait(false);
                outbox.Writer.TryWrite(MakeResponse(envelope.RequestId, result));

                if (envelope.Type == "shutdown")
                {
                    HostLog.Write("收到 shutdown 命令，通信循环结束。");
                    break;
                }
            }
        }
        finally
        {
            // Pipe closure does not cancel a business action; avoid deactivation during writes.
            if (activeActionTask is not null)
                try { await activeActionTask.ConfigureAwait(false); } catch (Exception ex) { HostLog.Write(ex.Message); }
            try
            {
                await app.Dispatcher.InvokeAsync(() => lifecycle.StopAsync())
                    .Task.Unwrap().WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
            }
            catch (Exception ex) { HostLog.Write($"[插件清理失败] {ex.Message}"); }
            if (context is PluginHostContext ctx2) ctx2.DetachOutbox();
            outbox.Writer.TryComplete();
            try { await writerTask.ConfigureAwait(false); } catch { }
            try { writer.Dispose(); } catch { }
            HostLog.Write("通信循环结束。");
        }

        return 0;
    }

    private static NamedPipeServerStream CreateNamedPipeServer(string pipeName)
    {
        const PipeOptions options = PipeOptions.WriteThrough | PipeOptions.Asynchronous;

        if (OperatingSystem.IsWindows())
        {
            var currentUser = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            if (currentUser is not null)
            {
                var security = new PipeSecurity();
                security.AddAccessRule(new PipeAccessRule(
                    currentUser, PipeAccessRights.ReadWrite, System.Security.AccessControl.AccessControlType.Allow));
                return NamedPipeServerStreamAcl.Create(
                    pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, options, 0, 0, security);
            }
        }

        return new NamedPipeServerStream(
            pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, options);
    }

    // ── 命令执行 ──────────────────────────────────────────────────

    private sealed class ActionControl(string requestId)
    {
        private readonly object gate = new();
        private readonly CancellationTokenSource cancellation = new();
        private readonly TaskCompletionSource<bool> capability = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool completing, completed, requested;
        private Task? cancelCallbacks;
        internal string RequestId { get; } = requestId;
        internal bool IsCompleted { get { lock (gate) return completed; } }
        internal CancellationToken Token => cancellation.Token;
        internal void SetCancelable(bool supported) => capability.TrySetResult(supported);
        internal async Task CompleteAsync()
        {
            Task? callbacks;
            lock (gate)
            {
                completing = true;
                capability.TrySetResult(false);
                callbacks = cancelCallbacks;
            }
            try
            {
                if (callbacks is not null) await callbacks.ConfigureAwait(false);
            }
            catch (Exception ex) { HostLog.Write($"取消回调失败：{ex.GetType().Name}"); }
            finally { cancellation.Dispose(); lock (gate) completed = true; }
        }
        internal async Task<bool> RequestCancelAsync()
        {
            if (!await capability.Task.ConfigureAwait(false)) return false;
            lock (gate)
            {
                if (completing || completed || requested) return false;
                requested = true;
                // CancelAsync sets the token but runs arbitrary plugin callbacks asynchronously.
                // An ACK is acknowledgement of the request, never confirmation of final outcome.
                cancelCallbacks = cancellation.CancelAsync();
                return true;
            }
        }
    }

    private static async Task<HostResult> ExecuteCommandAsync(
        IPluginModule ext, IPluginHostContext context, PluginLifecycle lifecycle, HostEnvelope envelope, ActionControl? control = null)
    {
        try
        {
            switch (envelope.Type)
            {
                case "handshake":
                    return HandleHandshake(envelope.Payload);

                case "metadata":
                    return GetMetadata(ext);

                case "settings-get":
                    if (ext is not IPluginSettings settings)
                        return new(false, "插件不支持设置。");
                    await lifecycle.EnsureInitializedAsync();
                    return new(true) { Settings = PluginSettingsValidation.Validate(settings.GetSettings()) };

                case "settings-save":
                    if (ext is not IPluginSettings saver || envelope.Payload is not { ValueKind: JsonValueKind.Object })
                        return new(false, "插件设置请求无效。");
                    await lifecycle.EnsureInitializedAsync();
                    var properties = envelope.Payload.Value.EnumerateObject().ToArray();
                    if (properties.Length > 32 || properties.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != properties.Length)
                        return new(false, "插件设置字段重复或过多。");
                    var values = envelope.Payload.Value.Deserialize<Dictionary<string, string>>();
                    PluginSettingsValidation.ValidateValues(saver.GetSettings(), values);
                    await saver.SaveSettingsAsync(values!);
                    return new(true);

                case "menu-items":
                    if (ext.HasContextMenu && ext is IPluginContextMenu)
                        await lifecycle.EnsureInitializedAsync();
                    return GetMenuItems(ext);

                case "menu-invoke":
                    if (ext.HasContextMenu && ext is IPluginContextMenu)
                        await lifecycle.EnsureInitializedAsync();
                    return await InvokeMenuItemAsync(ext, envelope.Payload);

                case "activate":
                    await lifecycle.EnsureInitializedAsync();
                    lifecycle.MarkUsed();
                    await ext.ActivateAsync(context).ConfigureAwait(true);
                    return new HostResult(true);

                case "plugin-action":
                    if (ext is IPluginActions && envelope.Payload is not null)
                        await lifecycle.EnsureInitializedAsync();
                    return await InvokePluginActionAsync(ext, envelope.Payload, control);

                case "deactivate":
                    await lifecycle.StopAsync(force: true);
                    return new HostResult(true);

                case "shutdown":
                    await lifecycle.StopAsync();
                    return new HostResult(true);

                default:
                    return new HostResult(false,
                        $"Unknown action: {envelope.Type}",
                        HostProtocol.ErrorUnknownCommand);
            }
        }
        catch (Exception ex)
        {
            HostLog.Write($"[命令执行异常] Type={envelope.Type}: {ex}");
            return new HostResult(false, envelope.Type == "plugin-action" ? "插件动作执行失败。" : ex.ToString(), HostProtocol.ErrorUnknownCommand);
        }
    }

    // All lifecycle calls run on the host dispatcher. Initialization must never
    // invoke the default action, which can have visible or destructive effects.
    private sealed class PluginLifecycle(IPluginModule module, IPluginHostContext context)
    {
        private bool initialized;
        private bool needsCleanup;

        public async Task EnsureInitializedAsync()
        {
            if (initialized) return;
            if (module is IPluginInitialization initialization)
            {
                needsCleanup = true;
                try { await initialization.InitializeAsync(context); }
                catch
                {
                    try { await StopAsync(); } catch { }
                    throw;
                }
            }
            initialized = true;
        }

        public void MarkUsed() => needsCleanup = true;

        public async Task StopAsync(bool force = false)
        {
            if (!needsCleanup && !force) return;
            needsCleanup = false;
            initialized = false;
            await module.DeactivateAsync();
        }
    }

    private static async Task<HostResult> InvokePluginActionAsync(IPluginModule ext, JsonElement? payload, ActionControl? control)
    {
        if (ext is not IPluginActions actions || payload is null)
            return new(false, "插件不支持此动作。");
        var request = payload.Value.Deserialize<PluginActionInvocation>();
        if (request is null)
            return new(false, "插件动作参数无效。");
        var outcome = await PluginActionDispatcher.ExecuteAsync(actions, request, control?.Token ?? default, control is null ? null : control.SetCancelable);
        return new(outcome.Completion == PluginActionCompletion.Completed,
            outcome.Completion == PluginActionCompletion.Failed ? outcome.Message ?? "插件动作未完成。" : null)
        { ActionOutcome = outcome };
    }

    private static HostResult GetMenuItems(IPluginModule ext)
    {
        if (!ext.HasContextMenu || ext is not IPluginContextMenu menu)
            return new(false, "插件不支持契约菜单。", HostProtocol.ErrorMenuUnsupported);
        var items = menu.GetMenuItems();
        if (items is null || items.Count > 100 || items.Any(i => i is null ||
                string.IsNullOrWhiteSpace(i.Id) || i.Id.Length > 128 ||
                string.IsNullOrWhiteSpace(i.Label) || i.Label.Length > 256) ||
            items.Select(i => i.Id).Distinct(StringComparer.Ordinal).Count() != items.Count)
            return new(false, "插件菜单格式无效。", HostProtocol.ErrorInvalidMenu);
        return new(true) { MenuItems = items.ToArray() };
    }

    private static async Task<HostResult> InvokeMenuItemAsync(IPluginModule ext, JsonElement? payload)
    {
        if (payload is not { ValueKind: JsonValueKind.String })
            return new(false, "缺少菜单项标识。", HostProtocol.ErrorInvalidMenu);
        string? id = payload.Value.GetString();
        var result = GetMenuItems(ext);
        if (!result.Ok) return result;
        if (!result.MenuItems!.Any(i => i.Id == id && i.Enabled))
            return new(false, "菜单项不存在或已禁用。", HostProtocol.ErrorInvalidMenu);
        await ((IPluginContextMenu)ext).InvokeMenuItemAsync(id!);
        return new(true);
    }

    private static HostResult HandleHandshake(JsonElement? payload)
    {
        HandshakeRequest? req;
        try { req = payload?.Deserialize<HandshakeRequest>(); }
        catch (JsonException ex)
        {
            return new HostResult(false,
                $"handshake payload 无效: {ex.Message}",
                HostProtocol.ErrorInvalidEnvelope);
        }

        if (req is null)
            return new HostResult(false, "缺少 handshake payload", HostProtocol.ErrorInvalidEnvelope);

        HostLog.Write($"收到握手请求: clientVersion={req.ClientVersion}, hostVersion={HostProtocol.Version}");

        if (req.ClientVersion != HostProtocol.Version)
        {
            string detail = $"协议版本不匹配：客户端 {req.ClientVersion}，宿主 {HostProtocol.Version}";
            HostLog.Write($"[握手失败] {detail}");
            return new HostResult(false, detail, HostProtocol.ErrorVersionMismatch);
        }

        return new HostResult(true);
    }

    private static HostResult GetMetadata(IPluginModule ext)
    {
        try
        {
            // 版本在宿主侧转换为字符串后再传输
            string version = ext.Version?.ToString() ?? "0.0";

            var meta = new ModuleMetadata(
                Id: ext.Id ?? string.Empty,
                Name: ext.Name ?? string.Empty,
                Version: version,
                Author: ext.Author ?? string.Empty,
                Description: ext.Description ?? string.Empty,
                HasContextMenu: ext.HasContextMenu,
                Icon: ext.IconData,
                MinHostApiVersion: ext.MinHostApiVersion)
            {
                Actions = ext is IPluginActions actions ? PluginActionDispatcher.ValidateForPlugin(actions) : null,
                HasSettings = ext is IPluginSettings
            };

            return new HostResult(true, null, null, meta);
        }
        catch (Exception ex)
        {
            HostLog.Write($"[元数据读取失败] {ex}");
            return new HostResult(false, ex.ToString(), HostProtocol.ErrorUnknownCommand);
        }
    }

    // ── 模块加载与校验 ─────────────────────────────────────────────

    private static bool IsPathUnderRoot(string fullModulePath, string rootPath, out string error)
    {
        error = string.Empty;
        try
        {
            string root = Path.GetFullPath(rootPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string mod = Path.GetFullPath(fullModulePath);

            if (string.Equals(mod, root, StringComparison.OrdinalIgnoreCase)) return true;

            if (mod.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return true;

            error = $"模块路径不在插件根目录内: module={mod}, root={root}";
            return false;
        }
        catch (Exception ex)
        {
            error = $"路径归一化失败: {ex.Message}";
            return false;
        }
    }

    private static string DescribeLoaderExceptions(ReflectionTypeLoadException rtle)
    {
        var messages = rtle.LoaderExceptions
            .Where(e => e is not null)
            .Select(e => e!.Message)
            .Distinct()
            .ToList();

        return messages.Count > 0
            ? string.Join("; ", messages)
            : $"types=[{string.Join(", ", rtle.Types?.Where(t => t is not null).Select(t => t!.FullName) ?? Array.Empty<string>())}]";
    }

    private static AssemblyLoadContext CreateLoadContext(string moduleFullPath)
    {
        var resolver = new AssemblyDependencyResolver(moduleFullPath);
        var alc = new AssemblyLoadContext($"ext-{Guid.NewGuid():N}", isCollectible: true);

        alc.Resolving += (context, assemblyName) =>
        {
            if (assemblyName.Name is null)
            {
                HostLog.Write("[依赖解析] assemblyName.Name 为 null，跳过");
                return null;
            }

            if (assemblyName.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase))
                return null;

            try
            {
                var shared = AssemblyLoadContext.Default.LoadFromAssemblyName(assemblyName);
                if (shared is not null) return shared;
            }
            catch (FileNotFoundException) { }

            var path = resolver.ResolveAssemblyToPath(assemblyName);
            if (path is not null) return context.LoadFromAssemblyPath(path);

            var fallback = Path.Combine(AppContext.BaseDirectory, assemblyName.Name + ".dll");
            if (File.Exists(fallback))
            {
                HostLog.Write($"[依赖解析] 使用 fallback: {fallback}");
                return context.LoadFromAssemblyPath(fallback);
            }

            HostLog.Write($"[依赖解析失败] 找不到 {assemblyName.Name}");
            return null;
        };

        alc.ResolvingUnmanagedDll += (context, libraryName) =>
        {
            var path = resolver.ResolveUnmanagedDllToPath(libraryName);
            if (path is not null) return NativeLibrary.Load(path);

            var candidate = libraryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                ? libraryName : libraryName + ".dll";
            var fallback = Path.Combine(AppContext.BaseDirectory, candidate);
            if (File.Exists(fallback)) return NativeLibrary.Load(fallback);
            return IntPtr.Zero;
        };

        return alc;
    }

    // ── 信封辅助 ─────────────────────────────────────────────────

    private static HostEnvelope MakeResponse(string requestId, HostResult result)
        => new(requestId, MessageKind.Response, "result", JsonSerializer.SerializeToElement(result));

    private static HostEnvelope MakeEvent(string type, object payload)
        => new(string.Empty, MessageKind.Event, type, JsonSerializer.SerializeToElement(payload));

    private static string Truncate(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Length <= maxLength ? text : text[..maxLength] + "…";
    }

    private static string? TryExtractRequestId(string rawJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

            if (doc.RootElement.TryGetProperty("RequestId", out var p)
                && p.ValueKind == JsonValueKind.String) return p.GetString();
            if (doc.RootElement.TryGetProperty("requestId", out var p2)
                && p2.ValueKind == JsonValueKind.String) return p2.GetString();
        }
        catch { }
        return null;
    }

    internal record ModuleLoadResult(
        bool Ok, string? Error, IPluginModule? Module, string? ErrorCode = null);
}

// ── context 实现（宿主侧内部） ────────────────────────────────────

internal sealed class PluginHostContext(
    string pluginId, string dataDir,
    ConcurrentQueue<ToastEvent> pending) : IPluginHostContext
{
    private readonly Lock _outboxLock = new();
    private ChannelWriter<HostEnvelope>? _outboxWriter;

    public string PluginId { get; } = pluginId;
    public string DataDirectory { get; } = dataDir;
    public int HostApiVersion => HostProtocol.Version;

    public void AttachOutbox(ChannelWriter<HostEnvelope> writer)
    {
        lock (_outboxLock)
        {
            _outboxWriter = writer;
        }
    }

    public void DetachOutbox()
    {
        lock (_outboxLock)
        {
            _outboxWriter = null;
        }
    }

    public void EnqueueOrSendToast(ToastEvent evt)
    {
        lock (_outboxLock)
        {
            if (_outboxWriter is null)
            {
                pending.Enqueue(evt);
            }
            else
            {
                _outboxWriter.TryWrite(new HostEnvelope(
                    string.Empty, MessageKind.Event, "toast",
                    JsonSerializer.SerializeToElement(evt)));
            }
        }
    }

    public void ShowToast(string message, ToastType type)
        => EnqueueOrSendToast(new ToastEvent(message, type));
}

// ── 日志 ────────────────────────────────────────────────────────

internal static class HostLog
{
    private const long MaxFileSizeBytes = 5 * 1024 * 1024;
    private const int MaxArchivedFiles = 3;

    private static readonly Lock _lock = new();
    private static string _logFile = "";
    private static string _logDir = "";

    public static void Init()
    {
        try
        {
            _logDir = Path.Combine(AppContext.BaseDirectory, "logs");
            if (!Directory.Exists(_logDir)) Directory.CreateDirectory(_logDir);
            _logFile = Path.Combine(_logDir, "PluginHost.log");
        }
        catch { }
    }

    public static void Write(string message)
    {
        if (string.IsNullOrEmpty(_logFile)) return;

        string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}\n";
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(line);

        try
        {
            lock (_lock)
            {
                long currentSize = 0;
                try { currentSize = new FileInfo(_logFile).Length; } catch { }

                if (currentSize + bytes.Length > MaxFileSizeBytes) RotateLocked();

                using var fs = new FileStream(
                    _logFile, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                fs.Write(bytes, 0, bytes.Length);
            }
        }
        catch { }
    }

    private static void RotateLocked()
    {
        try
        {
            string oldest = ArchivePath(MaxArchivedFiles);
            if (File.Exists(oldest)) File.Delete(oldest);

            for (int i = MaxArchivedFiles - 1; i >= 1; i--)
            {
                string from = ArchivePath(i);
                string to = ArchivePath(i + 1);
                if (File.Exists(from))
                {
                    if (File.Exists(to)) File.Delete(to);
                    File.Move(from, to);
                }
            }

            string first = ArchivePath(1);
            if (File.Exists(first)) File.Delete(first);
            if (File.Exists(_logFile)) File.Move(_logFile, first);
        }
        catch { }
    }

    private static string ArchivePath(int index)
        => Path.Combine(_logDir, $"PluginHost.log.{index}");
}
