using System.Runtime.InteropServices;
using System.Collections.Concurrent;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using Shortpad.Contracts.Plugins;
using System.Threading.Tasks;
using System.Diagnostics;
using Shortpad.Managers;
using System.Text.Json;
using System.Threading;
using System.IO.Pipes;
using System.Text;
using System.IO;

namespace Shortpad.Plugins
{
    /// <summary>
    /// 通过外部宿主进程加载插件，防止扩展崩溃牵连主程序
    /// 线程模型：
    /// - _lifecycleGate 串行化 LoadModule / UnloadModule / UnloadAll 的整个流程（允许长时间等待，但不在持锁期间 BeginInvoke/Invoke 到 UI）
    /// - _hostsLock 只保护 _hosts 字典的增删查，锁内不做任何 IO 或等待
    /// - _isShuttingDown 在 UnloadAll 开始时置位，之后任何新宿主都不会再登记
    /// </summary>
    public class ModuleLoader
    {
        internal event Action? PluginStateChanged;

        private void NotifyPluginStateChanged()
        {
            var handlers = PluginStateChanged;
            if (handlers is null) return;
            foreach (Action handler in handlers.GetInvocationList())
                try { handler(); } catch (Exception ex) { Debug.WriteLine(ex); }
        }
        private static readonly TimeSpan GateWaitTimeout = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan ShutdownBudget = TimeSpan.FromSeconds(3);
        private const int CommandTimeoutMs = 5000;
        private const int HandshakeTimeoutMs = 3000;

        /// <summary>
        /// 键为模块**完整路径**（归一化后，Windows 下 OrdinalIgnoreCase）。
        /// 不再使用文件名作为键，避免同名 DLL 被互相覆盖。
        /// </summary>
        private readonly Dictionary<string, PluginHostHandle> _hosts = new(StringComparer.OrdinalIgnoreCase);
        private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
        private readonly Dictionary<string, InteractivePluginLease> _interactiveHosts = new(StringComparer.OrdinalIgnoreCase);
        private readonly string? _pluginRootOverride, _pluginDataOverride, _hostOverride;
        private readonly PluginAvailabilityStore? _availabilityOverride;

        public ModuleLoader() { }

        // Allows real isolated host testing without editing the user's plugin directory or availability store.
        internal ModuleLoader(string pluginRoot, string dataRoot, string availabilityFile, string hostExecutable)
        {
            _pluginRootOverride = Path.GetFullPath(pluginRoot);
            _pluginDataOverride = Path.GetFullPath(dataRoot);
            _hostOverride = Path.GetFullPath(hostExecutable);
            _availabilityOverride = new PluginAvailabilityStore(_pluginRootOverride, availabilityFile);
        }

        private PluginAvailabilityStore Availability => _availabilityOverride ?? PluginAvailabilityStore.Current;
        private string PluginDataRoot => _pluginDataOverride ?? Path.GetFullPath(Shortpad.Helpers.Platform.AppPathHelper.PluginDataFolder);
        private readonly ToastManager _toast = new();
        private readonly object _hostsLock = new();
        private volatile bool _isShuttingDown;

        /// <summary>
        /// 加载并激活扩展；若宿主进程已在运行且连接正常，则直接向其发送 activate 指令
        /// </summary>
        public void LoadModule(string modulePath)
            => TryLoadModule(modulePath);

        internal bool TryLoadModule(string modulePath, PluginActionInvocation? invocation = null,
            CancellationToken cancellationToken = default, Action<PluginActionDefinition>? started = null)
        {
            if (_isShuttingDown) return false;

            if (!_lifecycleGate.Wait(GateWaitTimeout))
            {
                _toast.Show("插件正在加载或卸载，请稍后再试", ToastType.Warning);
                return false;
            }

            try
            {
                if (_isShuttingDown) return false;
                return LoadModuleCore(modulePath, invocation, cancellationToken, started);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                _toast.Show($"加载或激活模块时出错：{Brief(ex.Message, "未知错误")}", ToastType.Error);
                return false;
            }
            finally
            {
                _lifecycleGate.Release();
            }
        }

        // 已验证的宿主与普通、未固定的宿主分开保留。
        internal bool LoadVerifiedModule(string modulePath, string hash, string id, Func<bool> authorized)
        {
            if (_isShuttingDown || !_lifecycleGate.Wait(GateWaitTimeout)) return false;
            try
            {
                string path = NormalizeHostKey(modulePath);
                if (_isShuttingDown || (HasInteractiveConflict(path, id) || HasUnknownExecutionConflict(path, id)) || !IsPathUnderRoot(path, GetDefaultPluginRoot()) ||
                    !Availability.IsEnabled(path) || !authorized()) return false;
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                string actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file));
                if (!string.Equals(actual, hash, StringComparison.Ordinal) || !authorized()) return false;
                string key = path + "|verified|" + hash + "|" + id;
                var existing = GetHost(key);
                if (existing is not null && IsHandleAlive(existing))
                {
                    if (!authorized() || HasInteractiveConflict(path, existing.Metadata?.Id)) return false;
                    ActivateHandle(existing);
                    return true;
                }
                if (existing is not null) DiscardHost(key, existing);
                StartNewHost(key, path, hash, id, authorized);
                return true;
            }
            finally { _lifecycleGate.Release(); }
        }

        /// <summary>
        /// 卸载单个插件的宿主进程。
        /// - 应用正在退出：交给 UnloadAll 处理，这里直接返回。
        /// - 拿不到 _lifecycleGate：说明有其它加载/卸载在进行，toast 提示后返回，
        ///   不再"绕过锁继续执行"（那样会与 LoadModule 并发修改 _hosts）。
        /// </summary>
        public void UnloadModule(string moduleName)
        {
            // 已经在 UnloadAll 里了，避免重复处理
            if (_isShuttingDown) return;

            if (!_lifecycleGate.Wait(GateWaitTimeout))
            {
                _toast.Show("插件正在加载或卸载，请稍后再试", ToastType.Warning);
                return;
            }

            try
            {
                lock (_hostsLock)
                    if (_interactiveHosts.Values.Any(l => string.Equals(l.Handle.ModulePath, NormalizeHostKey(moduleName), StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(Path.GetFileNameWithoutExtension(l.Handle.ModulePath), moduleName, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("请先关闭插件设置或菜单。");
                lock (_hostsLock)
                    if (_hosts.Values.Any(h => (h.HasTimedOutCommand || h.ActionResultUnknown) && !IsProcessExited(h.Process) &&
                        (string.Equals(h.ModulePath, NormalizeHostKey(moduleName), StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(Path.GetFileNameWithoutExtension(h.ModulePath), moduleName, StringComparison.OrdinalIgnoreCase))))
                        throw new InvalidOperationException("请等待上次插件操作结果确认。");
                PluginHostHandle? handle = RemoveHost(moduleName);
                if (handle is not null)
                {
                    ShutdownHandles(
                        new List<(string Name, PluginHostHandle Handle)> { (moduleName, handle) },
                        DateTime.UtcNow + ShutdownBudget);
                    NotifyPluginStateChanged();
                }
            }
            finally
            {
                _lifecycleGate.Release();
            }
        }

        /// <summary>停止该文件关联的普通及已验证宿主，不删除插件或数据。</summary>
        internal void UnloadPluginFile(string path) => WithExclusivePluginFile(path, UnloadPluginFileCore);

        /// <summary>状态提交与停止宿主使用相同生命周期锁，冲突时不修改禁用记录。</summary>
        internal void SetPluginEnabled(string path, bool enabled) => WithExclusivePluginFile(path, full =>
        {
            Availability.SetEnabled(full, enabled);
            if (!enabled) UnloadPluginFileCore(full);
        });

        internal void UninstallPluginFile(string path) => WithExclusivePluginFile(path, full =>
        {
            bool wasEnabled = Availability.IsEnabled(full);
            Availability.SetEnabled(full, false);
            try
            {
                UnloadPluginFileCore(full);
                File.Delete(full);
            }
            catch (Exception removalError)
            {
                // Failed removal keeps the previous availability if the module is still installed.
                // Once removed, keep the disabled record; do not silently resurrect the old state.
                if (wasEnabled && File.Exists(full))
                {
                    try { Availability.SetEnabled(full, true); }
                    catch (Exception restoreError)
                    { throw new AggregateException("卸载失败，且无法恢复原启用状态。", removalError, restoreError); }
                }
                throw;
            }
        });

        internal void ReplacePluginFile(string path, string stagedFile, bool overwrite) => WithExclusivePluginFile(path, full =>
        {
            bool wasEnabled = Availability.IsEnabled(full);
            Availability.SetEnabled(full, false);
            try
            {
                UnloadPluginFileCore(full);
                File.Move(stagedFile, full, overwrite);
            }
            finally
            {
                if (wasEnabled) Availability.SetEnabled(full, true);
            }
        });

        private void WithExclusivePluginFile(string path, Action<string> operation)
        {
            string full = NormalizeHostKey(path);
            // Validate root/extension without mutating the availability record.
            Availability.GetKey(full);
            if (!_lifecycleGate.Wait(GateWaitTimeout))
                throw new InvalidOperationException("插件正在加载或卸载，请稍后重试。");
            try
            {
                if (_isShuttingDown) throw new InvalidOperationException("程序正在退出。");
                lock (_hostsLock)
                {
                    if (HasInteractiveConflict(full, null) ||
                        _hosts.Values.Where(h => string.Equals(h.ModulePath, full, StringComparison.OrdinalIgnoreCase))
                            .Any(h => HasInteractiveConflict(full, h.Metadata?.Id) || h.HasTimedOutCommand || h.ActionResultUnknown))
                        throw new InvalidOperationException("请先关闭插件设置或菜单，并等待上次操作结果确认。");
                }
                operation(full);
            }
            finally { _lifecycleGate.Release(); }
        }

        // Caller holds the lifecycle gate and has already checked any interactive lease.
        private void UnloadPluginFileCore(string full)
        {
            List<(string Name, PluginHostHandle Handle)> handles;
            lock (_hostsLock)
            {
                handles = _hosts.Where(x => string.Equals(x.Value.ModulePath, full, StringComparison.OrdinalIgnoreCase))
                    .Select(x => (x.Key, x.Value)).ToList();
                foreach (var item in handles) _hosts.Remove(item.Name);
            }
            ShutdownHandles(handles, DateTime.UtcNow + ShutdownBudget);
            NotifyPluginStateChanged();
        }

        /// <summary>通过临时宿主读取信息，不调用插件的 ActivateAsync。</summary>
        internal ModuleMetadata InspectPluginFile(string path)
        {
            string full = NormalizeHostKey(path);
            string root = GetDefaultPluginRoot();
            if (!IsPathUnderRoot(full, root) || !Availability.IsEnabled(full))
                throw new UnauthorizedAccessException("插件不在插件目录内或已禁用。");
            if (!_lifecycleGate.Wait(GateWaitTimeout))
                throw new InvalidOperationException("插件正在加载或卸载，请稍后重试。");
            Process? process = null;
            PluginHostHandle? handle = null;
            try
            {
                if (_isShuttingDown || HasInteractiveConflict(full, null) || !Availability.IsEnabled(full))
                    throw new UnauthorizedAccessException("插件已禁用或程序正在退出。");
                string pipe = $"{HostProtocol.PipePrefix}{Guid.NewGuid():N}";
                process = StartHostProcess(ResolveHostExecutable(), full, pipe, root,
                    PluginDataRoot);
                handle = ConnectToHost(pipe, process, full);
                return RequestMetadata(handle);
            }
            finally
            {
                if (handle is not null)
                {
                    var deadline = DateTime.UtcNow + ShutdownBudget;
                    TrySendBeforeDeadline(handle, "shutdown", deadline);
                    WaitForProcessExit(process, deadline);
                    handle.Dispose();
                }
                else if (process is not null)
                {
                    try { if (!process.HasExited) process.Kill(true); } catch { }
                    process.Dispose();
                }
                _lifecycleGate.Release();
            }
        }

        // All access to interactive leases is synchronized with ordinary/verified registration.
        private bool HasInteractiveConflict(string path, string? id)
        {
            lock (_hostsLock)
                return _interactiveHosts.Values.Any(l =>
                    string.Equals(l.Handle.ModulePath, path, StringComparison.OrdinalIgnoreCase) ||
                    id is not null && string.Equals(l.Handle.Metadata?.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        private bool HasUnknownExecutionConflict(string path, string? id)
        {
            lock (_hostsLock)
                return _hosts.Values.Any(h => (h.HasTimedOutCommand || h.ActionResultUnknown) && !IsProcessExited(h.Process) &&
                    (string.Equals(h.ModulePath, path, StringComparison.OrdinalIgnoreCase) ||
                        id is not null && string.Equals(h.Metadata?.Id, id, StringComparison.OrdinalIgnoreCase)));
        }

        private sealed class InteractivePluginLease
        {
            internal ModuleLoader Loader { get; }
            internal PluginHostHandle Handle { get; }
            internal bool OwnsHandle { get; }
            private int _closed;

            internal InteractivePluginLease(ModuleLoader loader, PluginHostHandle handle, bool ownsHandle)
            { Loader = loader; Handle = handle; OwnsHandle = ownsHandle; }

            internal static InteractivePluginLease Open(ModuleLoader loader, string path)
            {
                // Caller holds lifecycle gate during open and initial IPC.
                string full = NormalizeHostKey(path);
                string root = loader.GetDefaultPluginRoot();
                if (loader._isShuttingDown || !IsPathUnderRoot(full, root) || !loader.Availability.IsEnabled(full))
                    throw new UnauthorizedAccessException("插件不在插件目录内或已禁用。");
                if (loader.HasInteractiveConflict(full, null) || loader.HasUnknownExecutionConflict(full, null))
                    throw new InvalidOperationException("此插件已有设置或菜单操作，请先关闭或等待上次操作完成。");

                KeyValuePair<string, PluginHostHandle>[] existing;
                lock (loader._hostsLock)
                    existing = loader._hosts.Where(p => string.Equals(p.Value.ModulePath, full, StringComparison.OrdinalIgnoreCase)).ToArray();
                // Never use the interactive route to downgrade a verified host into an unpinned one.
                if (existing.Length != 0)
                {
                    if (existing.Length != 1 || !string.Equals(existing[0].Key, full, StringComparison.OrdinalIgnoreCase) ||
                        !IsHandleAlive(existing[0].Value) || !IsModuleUnchanged(existing[0].Value))
                        throw new InvalidOperationException("此插件已有已验证或失效宿主，请先停止后重新打开。");
                    var borrowed = new InteractivePluginLease(loader, existing[0].Value, false);
                    borrowed.ValidateIdentity();
                    borrowed.Register();
                    return borrowed;
                }

                string pipe = $"{HostProtocol.PipePrefix}{Guid.NewGuid():N}";
                Process process = StartHostProcess(loader.ResolveHostExecutable(), full, pipe, root, loader.PluginDataRoot);
                PluginHostHandle? handle = null;
                InteractivePluginLease? lease = null;
                try
                {
                    handle = loader.ConnectToHost(pipe, process, full);
                    lease = new InteractivePluginLease(loader, handle, true);
                    loader.RequestMetadata(handle);
                    lease.ValidateIdentity();
                    lease.Register();
                    return lease;
                }
                catch
                {
                    if (handle is not null) handle.Dispose();
                    else
                    {
                        try { if (!process.HasExited) process.Kill(true); } catch { }
                        process.Dispose();
                    }
                    throw;
                }
            }

            private void Register()
            {
                lock (Loader._hostsLock)
                {
                    if (Loader._isShuttingDown) throw new InvalidOperationException("程序正在退出。");
                    Loader._interactiveHosts.Add(Handle.ModulePath, this);
                }
            }

            private void ValidateIdentity()
            {
                string id = Handle.Metadata?.Id ?? throw new InvalidOperationException("插件身份未知。");
                lock (Loader._hostsLock)
                    if (Loader._hosts.Values.Any(h => !ReferenceEquals(h, Handle) &&
                            string.Equals(h.Metadata?.Id, id, StringComparison.OrdinalIgnoreCase)) ||
                        Loader._interactiveHosts.Values.Any(l => !ReferenceEquals(l, this) &&
                            string.Equals(l.Handle.Metadata?.Id, id, StringComparison.OrdinalIgnoreCase)))
                        throw new InvalidOperationException("另一个插件宿主正在使用相同的插件数据，请先关闭。");
            }

            internal void ValidateCurrent()
            {
                if (Volatile.Read(ref _closed) != 0 || Loader._isShuttingDown ||
                    !Loader.Availability.IsEnabled(Handle.ModulePath) || !IsHandleAlive(Handle) || !IsModuleUnchanged(Handle))
                    throw new InvalidOperationException("插件设置或菜单已失效，请重新打开。");
                lock (Loader._hostsLock)
                {
                    if (!Loader._interactiveHosts.TryGetValue(Handle.ModulePath, out var current) || !ReferenceEquals(current, this))
                        throw new InvalidOperationException("插件会话已关闭，请重新打开。");
                    if (!OwnsHandle && (!Loader._hosts.TryGetValue(Handle.ModulePath, out var host) || !ReferenceEquals(host, Handle)))
                        throw new InvalidOperationException("插件宿主已更换，请重新打开。");
                }
                ValidateIdentity();
            }

            // Closing a form is not cancellation. Reserve the path (and ID) until outstanding
            // IPC settles and an owned temporary process exits; app exit alone has a shutdown budget.
            internal void Close()
            {
                if (Interlocked.Exchange(ref _closed, 1) != 0) return;
                _ = Task.Run(FinishCloseAsync);
            }

            private async Task FinishCloseAsync()
            {
                try
                {
                    // Wait for any Save/Invoke that acquired the lifecycle gate before Close.
                    await Loader._lifecycleGate.WaitAsync().ConfigureAwait(false);
                    Loader._lifecycleGate.Release();
                    while (!Loader._isShuttingDown && Handle.HasTimedOutCommand && !IsProcessExited(Handle.Process))
                        await Task.Delay(200).ConfigureAwait(false);
                    if (Loader._isShuttingDown) return;
                    if (OwnsHandle)
                    {
                        await Loader._lifecycleGate.WaitAsync().ConfigureAwait(false);
                        try
                        {
                            if (Loader._isShuttingDown) return;
                            if (IsHandleAlive(Handle))
                                TrySendBeforeDeadline(Handle, "shutdown", DateTime.UtcNow + TimeSpan.FromSeconds(5));
                        }
                        finally { Loader._lifecycleGate.Release(); }
                        while (!Loader._isShuttingDown && !IsProcessExited(Handle.Process))
                            await Task.Delay(200).ConfigureAwait(false);
                        if (Loader._isShuttingDown) return;
                        Handle.Dispose();
                    }
                }
                finally
                {
                    // On application shutdown, UnloadAll owns the registered temporary handle.
                    if (!Loader._isShuttingDown)
                        lock (Loader._hostsLock)
                            if (Loader._interactiveHosts.TryGetValue(Handle.ModulePath, out var current) && ReferenceEquals(current, this))
                                Loader._interactiveHosts.Remove(Handle.ModulePath);
                }
            }
        }

        internal sealed class PluginMenuSession : IDisposable
        {
            private readonly InteractivePluginLease _lease;
            internal IReadOnlyList<PluginMenuItem> Items { get; }
            private PluginMenuSession(InteractivePluginLease lease, IReadOnlyList<PluginMenuItem> items)
            { _lease = lease; Items = items; }

            internal static PluginMenuSession Open(ModuleLoader loader, string path)
            {
                if (!loader._lifecycleGate.Wait(GateWaitTimeout))
                    throw new InvalidOperationException("插件正在加载或卸载，请稍后重试。");
                InteractivePluginLease? lease = null;
                try
                {
                    lease = InteractivePluginLease.Open(loader, path);
                    lease.ValidateCurrent();
                    var result = SendCommand(lease.Handle, new HostCommand("menu-items"));
                    if (!result.Ok || result.MenuItems is null)
                        throw new InvalidOperationException(Brief(result.Error, "读取插件菜单失败。"));
                    return new PluginMenuSession(lease, result.MenuItems);
                }
                catch { lease?.Close(); throw; }
                finally { loader._lifecycleGate.Release(); }
            }

            internal void Invoke(string id)
            {
                if (!_lease.Loader._lifecycleGate.Wait(GateWaitTimeout))
                    throw new InvalidOperationException("插件正在加载或卸载，请稍后重试。");
                try
                {
                    _lease.ValidateCurrent();
                    if (!Items.Any(i => i.Id == id && i.Enabled))
                        throw new InvalidOperationException("插件菜单已失效，请重新打开。");
                    var result = SendCommand(_lease.Handle, new HostCommand("menu-invoke", JsonSerializer.SerializeToElement(id)));
                    if (!result.Ok) throw new InvalidOperationException(Brief(result.Error, "插件菜单执行失败。"));
                }
                finally { _lease.Loader._lifecycleGate.Release(); }
            }
            public void Dispose() => _lease.Close();
        }

        internal sealed class PluginSettingsSession : IDisposable
        {
            private readonly InteractivePluginLease _lease;
            private bool _saveUncertain;
            internal PluginSettingsPage Page { get; }

            private PluginSettingsSession(InteractivePluginLease lease, PluginSettingsPage page)
            { _lease = lease; Page = PluginSettingsValidation.Validate(page); }

            internal static PluginSettingsSession Open(ModuleLoader loader, string path)
            {
                if (!loader._lifecycleGate.Wait(GateWaitTimeout))
                    throw new InvalidOperationException("插件正在加载或卸载，请稍后重试。");
                InteractivePluginLease? lease = null;
                try
                {
                    lease = InteractivePluginLease.Open(loader, path);
                    lease.ValidateCurrent();
                    if (lease.Handle.Metadata?.HasSettings != true)
                        throw new InvalidOperationException("插件不支持设置。");
                    var result = SendCommand(lease.Handle, new HostCommand("settings-get"));
                    if (!result.Ok || result.Settings is null)
                        throw new InvalidOperationException(Brief(result.Error, "读取插件设置失败。"));
                    return new PluginSettingsSession(lease, result.Settings);
                }
                catch { lease?.Close(); throw; }
                finally { loader._lifecycleGate.Release(); }
            }

            internal void Save(IReadOnlyDictionary<string, string> values)
            {
                if (!_lease.Loader._lifecycleGate.Wait(GateWaitTimeout))
                    throw new InvalidOperationException("插件正在加载或卸载，请稍后重试。");
                try
                {
                    _lease.ValidateCurrent();
                    if (_saveUncertain)
                        throw new InvalidOperationException("上次保存结果未知，请关闭设置，等待宿主完成后重新打开核对。");
                    PluginSettingsValidation.ValidateValues(Page, values);
                    HostResult result;
                    try { result = SendCommand(_lease.Handle, new HostCommand("settings-save", JsonSerializer.SerializeToElement(values))); }
                    catch (Exception ex) when (ex is TimeoutException or IOException or ObjectDisposedException)
                    { _saveUncertain = true; throw; }
                    if (!result.Ok) throw new InvalidOperationException(Brief(result.Error, "保存插件设置失败。"));
                }
                finally { _lease.Loader._lifecycleGate.Release(); }
            }
            public void Dispose() => _lease.Close();
        }

        /// <summary>
        /// 关闭所有插件宿主
        /// 整体受时间预算限制，内部异常全部吞掉，保证调用方（OnExit）能继续后续清理
        /// </summary>
        public void UnloadAll()
        {
            // 先置位：之后的 LoadModule 直接返回，正在进行的加载在登记时会被拒绝
            _isShuttingDown = true;

            bool gateHeld = _lifecycleGate.Wait(GateWaitTimeout);
            try
            {
                List<(string Name, PluginHostHandle Handle)> snapshot;
                lock (_hostsLock)
                {
                    snapshot = _hosts.Select(kv => (Name: kv.Key, Handle: kv.Value)).Concat(
                        _interactiveHosts.Values.Where(l => l.OwnsHandle).Select(l => (Name: l.Handle.ModulePath, Handle: l.Handle))).ToList();
                    _interactiveHosts.Clear();
                    _hosts.Clear();
                }

                ShutdownHandles(snapshot, DateTime.UtcNow + ShutdownBudget);
                NotifyPluginStateChanged();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ModuleLoader] UnloadAll 异常: {ex}");
            }
            finally
            {
                if (gateHeld) _lifecycleGate.Release();
            }
        }

        /// <summary>
        /// 读取指定插件的缓存元数据。返回 null 表示当前没有活跃宿主，或元数据尚未取到。
        /// 不发起 IPC，纯内存读取，UI 列表可直接调用。
        /// </summary>
        public ModuleMetadata? TryGetCachedMetadata(string modulePath)
        {
            if (string.IsNullOrEmpty(modulePath)) return null;

            string key = NormalizeHostKey(modulePath);
            PluginHostHandle? handle = GetHost(key);
            return handle?.Metadata;
        }

        /// <summary>
        /// 枚举所有活跃宿主的缓存元数据，供插件列表使用。
        /// 返回快照，调用方可以安全遍历。
        /// </summary>
        public IReadOnlyList<(string ModulePath, ModuleMetadata Metadata)> GetAllCachedMetadata()
        {
            lock (_hostsLock)
            {
                return _hosts.Values
                    .Where(h => h.Metadata is not null)
                    .Select(h => (h.ModulePath, h.Metadata!))
                    .ToList();
            }
        }

        /// <summary>
        /// 返回插件的数据目录路径（不做删除）。UI 弹"是否保留数据"时用来显示路径。
        /// 目录可能不存在（扩展从未激活过）。
        /// </summary>
        public string GetPluginDataPath(string pluginId)
            => HostProtocol.GetPluginDataDirectory(PluginDataRoot, pluginId);

        /// <summary>
        /// 卸载后按用户选择删除插件的数据目录。
        /// 调用方应在确认"不保留数据"后再调用；本方法吞掉异常（文件占用等），只记日志。
        /// </summary>
        public void DeletePluginData(string pluginId)
        {
            if (!HostProtocol.IsValidPluginId(pluginId))
            {
                Debug.WriteLine($"[ModuleLoader] 拒绝删除非法插件 Id 的数据目录: '{pluginId}'");
                return;
            }

            try
            {
                string deletedPath = HostProtocol.DeletePluginDataDirectory(
                    PluginDataRoot, pluginId);
                Debug.WriteLine($"[ModuleLoader] 已处理数据目录: {deletedPath}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ModuleLoader] 删除数据目录失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 调用方需已持有 _lifecycleGate。
        /// 复用校验：进程存活、连接正常、模块文件时间戳一致，三者全满足才复用。
        /// </summary>
        private bool LoadModuleCore(string modulePath, PluginActionInvocation? invocation, CancellationToken cancellationToken, Action<PluginActionDefinition>? started)
        {
            string moduleKey = NormalizeHostKey(modulePath);
            if (HasInteractiveConflict(moduleKey, GetHost(moduleKey)?.Metadata?.Id) || HasUnknownExecutionConflict(moduleKey, GetHost(moduleKey)?.Metadata?.Id)) return false;
            string pluginRoot = GetDefaultPluginRoot();
            if (!IsPathUnderRoot(moduleKey, pluginRoot))
            {
                _toast.Show($"插件模块不在插件目录内（{pluginRoot}），已取消加载", ToastType.Warning);
                return false;
            }
            if (!Availability.IsEnabled(moduleKey))
            {
                _toast.Show("此插件已被禁用，请在插件管理中启用。", ToastType.Warning);
                return false;
            }

            PluginHostHandle? existing = GetHost(moduleKey);
            if (existing is not null)
            {
                if (existing.ActionResultUnknown && !IsProcessExited(existing.Process))
                    throw new InvalidOperationException("上次插件动作结果未知，请等待宿主退出。");
                bool alive = IsHandleAlive(existing);
                bool unchanged = alive && IsModuleUnchanged(existing);

                if (unchanged)
                {
                    try
                    {
                        ActivateHandle(existing, invocation, cancellationToken, started);
                        return true;
                    }
                    catch (Exception ex) when (invocation is null && (ex is IOException or ObjectDisposedException))
                    {
                        // 连接已不可用：丢弃旧句柄，下面重建
                    }
                }

                DiscardHost(moduleKey, existing);
            }

            StartNewHost(moduleKey, moduleKey, invocation: invocation, cancellationToken: cancellationToken, started: started);
            return true;
        }

        /// <summary>
        /// 启动新宿主并完成激活。调用方需已持有 _lifecycleGate。
        /// moduleKey 是登记表键（完整路径），displayName 仅用于日志 / toast。
        /// 任何一步失败都会清理进程和管道，并撤销登记。
        /// </summary>
        private void StartNewHost(string moduleKey, string modulePath, string? hash = null, string? id = null, Func<bool>? authorized = null,
            PluginActionInvocation? invocation = null, CancellationToken cancellationToken = default,
            Action<PluginActionDefinition>? started = null)
        {
            string hostPath = ResolveHostExecutable();
            string pipeName = $"{HostProtocol.PipePrefix}{Guid.NewGuid():N}";
            string pluginRoot = GetDefaultPluginRoot();
            string pluginDataRoot = PluginDataRoot;

            if (authorized is not null && !authorized()) throw new UnauthorizedAccessException("插件授权已撤回。");
            Process process = StartHostProcess(hostPath, modulePath, pipeName, pluginRoot, pluginDataRoot, hash, id);
            PluginHostHandle? handle = null;
            bool registered = false;

            try
            {
                process.Exited += (_, _) => OnProcessExited(moduleKey, process);
                process.EnableRaisingEvents = true;

                handle = ConnectToHost(pipeName, process, modulePath);
                var metadata = RequestMetadata(handle);
                if (id is not null && !string.Equals(metadata.Id, id, StringComparison.Ordinal))
                    throw new UnauthorizedAccessException("插件身份不匹配。");

                if (HasInteractiveConflict(modulePath, metadata.Id) || HasUnknownExecutionConflict(modulePath, metadata.Id))
                    throw new InvalidOperationException("同一插件正在进行设置或菜单操作，请关闭后重试。");
                if (!TryRegisterHost(moduleKey, handle))
                {
                    throw new InvalidOperationException("应用正在退出，已取消加载插件");
                }
                registered = true;

                if (authorized is not null && !authorized()) throw new UnauthorizedAccessException("插件授权已撤回。");
                ActivateHandle(handle, invocation, cancellationToken, started);
                handle.Ready = true;
                NotifyPluginStateChanged();
            }
            catch (OperationCanceledException) when (registered && handle is not null && cancellationToken.IsCancellationRequested)
            {
                handle.Ready = true;
                NotifyPluginStateChanged();
                throw;
            }
            catch (Exception ex) when (registered && handle is not null && invocation is not null &&
                (ex is IOException or ObjectDisposedException))
            {
                // A transport failure is not proof that a named action never ran; retain the
                // process and prohibit automatic retries or forceful cleanup until it exits.
                handle.ActionResultUnknown = true;
                handle.Ready = true;
                NotifyPluginStateChanged();
                throw;
            }
            catch (TimeoutException) when (registered && handle is not null && handle.HasTimedOutCommand)
            {
                // 动作可能已开始。保留宿主等待迟到的响应，避免超时清理中断动作。
                handle.Ready = true;
                NotifyPluginStateChanged();
                throw;
            }
            catch
            {
                if (handle is not null)
                {
                    if (registered) RemoveHostIfCurrent(moduleKey, handle);

                    ReleaseHandle(
                        handle,
                        graceful: registered,
                        deadline: DateTime.UtcNow + TimeSpan.FromMilliseconds(1500));
                }
                else
                {
                    try { process.Kill(true); } catch { }
                    try { process.Dispose(); } catch { }
                }

                throw;
            }
        }

        private static Process StartHostProcess(
            string hostPath,
            string modulePath,
            string pipeName,
            string pluginRoot,
            string pluginDataRoot, string? hash = null, string? id = null)
        {
            var psi = new ProcessStartInfo
            {
                FileName = hostPath,
                ArgumentList = { modulePath, pipeName, pluginRoot, pluginDataRoot },
                UseShellExecute = false,
                CreateNoWindow = false,
                WorkingDirectory = Path.GetDirectoryName(hostPath) ?? AppContext.BaseDirectory
            };

            if (hash is not null && id is not null)
            {
                psi.ArgumentList.Add("--verified-sha256");
                psi.ArgumentList.Add(hash);
                psi.ArgumentList.Add(id);
            }

            var process = Process.Start(psi)
                          ?? throw new InvalidOperationException("无法启动插件宿主进程");

            if (process.HasExited)
            {
                string reason = DescribeProcessExit(process);
                process.Dispose();
                throw new InvalidOperationException($"插件宿主启动失败：{reason}");
            }

            return process;
        }

        private string GetDefaultPluginRoot()
            => _pluginRootOverride ?? Path.GetFullPath(Shortpad.Helpers.Platform.AppPathHelper.PluginFolder);

        private static bool IsPathUnderRoot(string fullModulePath, string rootPath)
        {
            try
            {
                string root = Path.GetFullPath(rootPath)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string mod = Path.GetFullPath(fullModulePath);

                return mod.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 宿主进程退出事件（线程池线程触发）。
        /// moduleKey 是登记表键；displayName 从 handle.ModulePath 现取。
        /// </summary>
        private void OnProcessExited(string moduleKey, Process process)
        {
            int exitCode;
            try { exitCode = process.ExitCode; }
            catch { exitCode = -1; }

            PluginHostHandle? removed = null;
            bool shouldWarn = false;

            lock (_hostsLock)
            {
                if (_hosts.TryGetValue(moduleKey, out var h) && ReferenceEquals(h.Process, process))
                {
                    _hosts.Remove(moduleKey);
                    removed = h;
                    shouldWarn = h.Ready && !_isShuttingDown;
                }
            }

            if (removed is null) return;

            ReleaseHandle(removed, graceful: false, deadline: DateTime.UtcNow);
            NotifyPluginStateChanged();

            if (shouldWarn)
            {
                string displayName = Path.GetFileNameWithoutExtension(removed.ModulePath);
                _toast.Show(
                    $"警告：扩展 {displayName} 意外退出（{DescribeExitCode(exitCode)}）",
                    ToastType.Warning);
            }
        }

        /// <summary>
        /// 向宿主发送 activate 并等待响应；失败抛异常，交由调用方决定是否重建。
        /// </summary>
        private void ActivateHandle(PluginHostHandle handle, PluginActionInvocation? invocation = null,
            CancellationToken cancellationToken = default, Action<PluginActionDefinition>? started = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var definition = invocation is null ? null : handle.Metadata?.Actions?.SingleOrDefault(a => a.Id == invocation.ActionId);
            bool rich = definition is not null && definition.ExecutionKind != PluginActionExecutionKind.Legacy;
            if (rich) started?.Invoke(definition!);
            HostResult result;
            try
            {
                result = SendCommand(handle, invocation is null ? new HostCommand("activate") :
                    new HostCommand("plugin-action", JsonSerializer.SerializeToElement(invocation)),
                    cancelToken: definition?.ExecutionKind == PluginActionExecutionKind.Cancellable ? cancellationToken : default,
                    lateResult: rich ? ShowLateActionResult : null);
            }
            catch (Exception ex) when (invocation is not null && (ex is IOException or ObjectDisposedException))
            {
                handle.ActionResultUnknown = true;
                throw;
            }

            if (rich && result.ActionOutcome is { } outcome)
            {
                if (outcome.Completion == PluginActionCompletion.Cancelled && cancellationToken.IsCancellationRequested)
                {
                    _toast.Show(Brief(outcome.Message, "插件已确认取消。"), ToastType.Common);
                    throw new OperationCanceledException(cancellationToken);
                }
                if (result.Ok && outcome.Completion == PluginActionCompletion.Completed)
                {
                    _toast.Show(Brief(outcome.Message, "插件动作已完成。"), ToastType.Success);
                    return;
                }
            }
            if (!result.Ok)
                throw new InvalidOperationException(Brief(result.Error, invocation is null ? "激活失败" : "插件动作未完成。"));
        }

        private void ShowLateActionResult(HostResult result)
        {
            var outcome = result.ActionOutcome;
            if (outcome?.Completion == PluginActionCompletion.Completed && result.Ok)
                _toast.Show("迟到结果： " + Brief(outcome.Message, "插件动作已完成。"), ToastType.Success);
            else if (outcome?.Completion == PluginActionCompletion.Cancelled)
                _toast.Show("迟到结果： " + Brief(outcome.Message, "插件已确认取消。"), ToastType.Common);
            else _toast.Show("迟到结果： " + Brief(result.Error ?? outcome?.Message, "插件动作未完成。"), ToastType.Warning);
        }

        /// <summary>
        /// 读取插件元数据并写入句柄缓存。
        /// 只应在 StartNewHost 的初始化流程中调用一次；后续 UI 直接读 handle.Metadata。
        /// </summary>
        private ModuleMetadata RequestMetadata(PluginHostHandle handle)
        {
            var response = SendCommand(handle, new HostCommand("metadata"));
            if (!response.Ok)
            {
                throw new InvalidOperationException(
                    $"读取插件元数据失败：{Brief(response.Error, "未知错误")}");
            }

            var meta = response.Metadata
                       ?? throw new InvalidOperationException("插件宿主未返回元数据");

            // 版本号按字符串保存。格式无效时只记录警告，不阻止加载，原样显示即可
            if (!Version.TryParse(meta.Version, out _))
            {
                Debug.WriteLine(
                    $"[ModuleLoader] 扩展 {meta.Id} 的版本号格式无效: '{meta.Version}'，按原样显示");
            }

            handle.Metadata = meta;
            return meta;
        }

        #region 宿主登记表（_hosts）的访问，所有操作都在 _hostsLock 内完成

        /// <summary>把任意形式的模块输入归一化为 _hosts 使用的完整路径键</summary>
        private static string NormalizeHostKey(string modulePathOrName)
        {
            try { return Path.GetFullPath(modulePathOrName); }
            catch { return modulePathOrName; }
        }

        /// <summary>
        /// 句柄可复用的前提之一：磁盘上的模块文件未被替换。
        /// 时间戳不同（或文件消失）时，旧进程可能仍在跑旧版本，必须重建。
        /// </summary>
        private static bool IsModuleUnchanged(PluginHostHandle handle)
        {
            try
            {
                if (!File.Exists(handle.ModulePath)) return false;
                return File.GetLastWriteTimeUtc(handle.ModulePath) == handle.FileTimestamp;
            }
            catch { return false; }
        }

        private PluginHostHandle? GetHost(string moduleKey)
        {
            lock (_hostsLock)
            {
                return _hosts.TryGetValue(moduleKey, out var h) ? h : null;
            }
        }

        /// <summary>
        /// 兼容两种输入：
        /// 1) 完整路径（归一化后直接命中）
        /// 2) 不带扩展名的模块名（遍历匹配 ModulePath 的文件名）
        /// 外部调用方 UnloadModule(name) 不需要改签名。
        /// </summary>
        private PluginHostHandle? RemoveHost(string moduleKeyOrName)
        {
            lock (_hostsLock)
            {
                string key = NormalizeHostKey(moduleKeyOrName);
                if (_hosts.TryGetValue(key, out var h))
                {
                    _hosts.Remove(key);
                    return h;
                }

                // 兼容：调用方传的是模块名
                foreach (var kv in _hosts)
                {
                    string nameOnly = Path.GetFileNameWithoutExtension(kv.Value.ModulePath);
                    if (string.Equals(nameOnly, moduleKeyOrName, StringComparison.OrdinalIgnoreCase))
                    {
                        _hosts.Remove(kv.Key);
                        return kv.Value;
                    }
                }

                return null;
            }
        }

        private bool TryRegisterHost(string moduleKey, PluginHostHandle handle)
        {
            lock (_hostsLock)
            {
                if (_isShuttingDown) return false;
                _hosts[moduleKey] = handle;
                return true;
            }
        }

        private void RemoveHostIfCurrent(string moduleKey, PluginHostHandle handle)
        {
            lock (_hostsLock)
            {
                if (_hosts.TryGetValue(moduleKey, out var current) && ReferenceEquals(current, handle))
                {
                    _hosts.Remove(moduleKey);
                }
            }
        }

        /// <summary>
        /// 丢弃已失效的句柄（连接断开 / 模块文件变更 / 握手失败后准备重建）。
        /// 连接已坏，没有优雅关闭的意义，直接强制释放。
        /// </summary>
        private void DiscardHost(string moduleKey, PluginHostHandle handle)
        {
            RemoveHostIfCurrent(moduleKey, handle);
            ReleaseHandle(handle, graceful: false, deadline: DateTime.UtcNow);
        }

        #endregion

        /// <summary>
        /// 统一释放入口。所有释放路径都经过这里。
        /// graceful=true：先尝试 deactivate / shutdown，然后在剩余预算内等待进程自行退出；
        ///                仍未退出时 Dispose（内部 Kill 兜底）。
        /// graceful=false：直接 Dispose（强制结束）。
        /// 调用方负责从 _hosts 中移除句柄。
        /// </summary>
        private static void ReleaseHandle(PluginHostHandle handle, bool graceful, DateTime deadline)
        {
            string moduleName = Path.GetFileNameWithoutExtension(handle.ModulePath);
            bool processExited = IsProcessExited(handle.Process);

            if (graceful && !processExited && IsHandleAlive(handle))
            {
                TrySendBeforeDeadline(handle, "deactivate", deadline);
                TrySendBeforeDeadline(handle, "shutdown", deadline);

                processExited = WaitForProcessExit(handle.Process, deadline);
                if (!processExited)
                {
                    Debug.WriteLine($"[ModuleLoader] 优雅关闭超时，强制释放 {moduleName}");
                }
            }
            else if (!processExited)
            {
                Debug.WriteLine($"[ModuleLoader] 强制释放 {moduleName}");
            }

            handle.Dispose();
        }

        /// <summary>
        /// 在预算内等待进程退出；返回 true 表示已退出。
        /// </summary>
        private static bool WaitForProcessExit(Process? process, DateTime deadline)
        {
            if (process is null) return false;
            if (IsProcessExited(process)) return true;

            int remainingMs = (int)Math.Max(0, (deadline - DateTime.UtcNow).TotalMilliseconds);
            if (remainingMs <= 0) return false;

            try { return process.WaitForExit(remainingMs); }
            catch { return IsProcessExited(process); }
        }

        /// <summary>
        /// 按时间预算关闭一组宿主：走优雅路径（deactivate → shutdown → 等待退出 → Dispose 兜底）。
        /// 单个宿主的异常只记录，不影响其它宿主。
        /// </summary>
        private static void ShutdownHandles(List<(string Name, PluginHostHandle Handle)> items, DateTime deadline)
        {
            if (items.Count == 0) return;

            var sendTasks = items
                .Where(item => !IsProcessExited(item.Handle.Process) && IsHandleAlive(item.Handle))
                .Select(item => Task.Run(() =>
                {
                    try
                    {
                        TrySendBeforeDeadline(item.Handle, "deactivate", deadline);
                        TrySendBeforeDeadline(item.Handle, "shutdown", deadline);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[ModuleLoader] 发送关闭指令给 {item.Name} 时出错: {ex.Message}");
                    }
                }))
                .ToArray();

            if (sendTasks.Length > 0)
            {
                try { Task.WaitAll(sendTasks); }
                catch { }
            }

            var waitTasks = items
                .Select(item => Task.Run(() => WaitForProcessExit(item.Handle.Process, deadline)))
                .ToArray();

            bool[] exitedResults;
            try
            {
                exitedResults = Task.WhenAll(waitTasks).GetAwaiter().GetResult();
            }
            catch
            {
                exitedResults = items.Select(item => IsProcessExited(item.Handle.Process)).ToArray();
            }

            for (int i = 0; i < items.Count; i++)
            {
                var (name, handle) = items[i];
                bool exited = i < exitedResults.Length && exitedResults[i];
                try
                {
                    if (!exited && !IsProcessExited(handle.Process))
                    {
                        Debug.WriteLine($"[ModuleLoader] 批量关闭超时，强制释放 {name}");
                    }
                    handle.Dispose();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ModuleLoader] 关闭插件 {name} 时出错: {ex}");
                    try { handle.Dispose(); } catch { }
                }
            }
        }

        /// <summary>
        /// 在预算内发送一次命令。
        /// 失败原因（超时 / 连接断开 / 进程已退出）只记录，由 ReleaseHandle 的
        /// WaitForProcessExit + Dispose 处理后续。
        /// </summary>
        private static void TrySendBeforeDeadline(PluginHostHandle handle, string action, DateTime deadline)
        {
            double remainingMs = (deadline - DateTime.UtcNow).TotalMilliseconds;
            if (remainingMs <= 0) return;

            int timeoutMs = (int)Math.Min(remainingMs, CommandTimeoutMs);
            try
            {
                SendCommand(handle, new HostCommand(action), timeoutMs);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ModuleLoader] 发送 {action} 失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 进程存活、管道连通、读取循环未结束，才认为句柄可复用
        /// </summary>
        private static bool IsHandleAlive(PluginHostHandle handle)
        {
            if (handle.ConnectionLost) return false;
            if (handle.Process is null || IsProcessExited(handle.Process)) return false;

            try { return handle.Pipe.IsConnected; }
            catch { return false; }
        }

        /// <summary>
        /// 进程是否已退出。进程对象为 null，或已释放 / 未关联时，视为已退出。
        /// </summary>
        private static bool IsProcessExited(Process? process)
        {
            if (process is null) return true;

            try
            {
                return process.HasExited;
            }
            catch (InvalidOperationException)
            {
                // 进程对象已被 Dispose，或未关联任何进程
                return true;
            }
        }

        // P3：GetNamedPipeServerProcessId —— 客户端侧获取管道对端（宿主）PID
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeServerProcessId(
            Microsoft.Win32.SafeHandles.SafePipeHandle pipe,
            out uint serverProcessId);

        /// <summary>
        /// 校验管道对端 PID 是否就是刚启动的宿主进程，防止连接到同名的错误进程。
        /// - 非 Windows 平台跳过（Named Pipe 在不同平台语义不同，当前只针对 Windows 做校验）
        /// - 只在 client.Connect 成功后调用，此时 SafePipeHandle 一定有效
        /// </summary>
        private static void VerifyServerProcessId(NamedPipeClientStream client, Process expectedProcess)
        {
            if (!OperatingSystem.IsWindows()) return;

            if (!GetNamedPipeServerProcessId(client.SafePipeHandle, out uint actualPid))
            {
                int err = Marshal.GetLastWin32Error();
                throw new IOException($"无法获取管道对端 PID（Win32 错误 {err}）");
            }

            if (actualPid != (uint)expectedProcess.Id)
            {
                throw new IOException(
                    $"管道对端 PID 不匹配：期望 {expectedProcess.Id}，实际 {actualPid}（可能的管道劫持）");
            }
        }

        /// <summary>
        /// 连接到插件宿主，启动后台读循环，并完成版本握手。
        /// 失败时释放自己创建的管道。
        /// 非静态：需要把同一个 ToastManager 实例注入句柄。
        /// </summary>
        private PluginHostHandle ConnectToHost(string pipeName, Process process, string modulePath)
        {
            var client = new NamedPipeClientStream(
                ".", pipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.WriteThrough);

            PluginHostHandle? handle = null;

            try
            {
                var timeoutMs = (int)TimeSpan.FromSeconds(10).TotalMilliseconds;

                Task.Run(() =>
                {
                    var sw = Stopwatch.StartNew();
                    while (!client.IsConnected && sw.ElapsedMilliseconds < timeoutMs)
                    {
                        if (IsProcessExited(process))
                            throw new IOException($"插件宿主已退出：{DescribeProcessExit(process)}");
                        try { client.Connect(200); } catch (TimeoutException) { }
                    }
                }).GetAwaiter().GetResult();

                if (!client.IsConnected)
                    throw new TimeoutException("连接插件宿主超时");

                VerifyServerProcessId(client, process);

                var reader = new StreamReader(client, Encoding.UTF8, false, 1024, leaveOpen: true);
                var writer = new StreamWriter(client, new UTF8Encoding(false), 1024, leaveOpen: true) { AutoFlush = true };

                handle = new PluginHostHandle(modulePath, client, reader, writer, _toast)
                {
                    Process = process
                };

                _ = Task.Run(() => ReadLoopAsync(handle));

                PerformHandshake(handle);

                return handle;
            }
            catch
            {
                if (handle is not null)
                {
                    try { handle.Dispose(); } catch { }
                }
                else
                {
                    try { client.Dispose(); } catch { }
                }
                throw;
            }
        }

        /// <summary>
        /// 连接建立后立即进行版本握手；不一致时抛出明确错误码。
        /// 必须在读循环启动之后调用，这样握手响应才能被投递到等待表。
        /// </summary>
        private static void PerformHandshake(PluginHostHandle handle)
        {
            var payload = JsonSerializer.SerializeToElement(new HandshakeRequest(HostProtocol.Version));
            var result = SendCommand(
                handle,
                new HostCommand("handshake", payload),
                HandshakeTimeoutMs);

            if (!result.Ok)
            {
                string code = result.ErrorCode ?? HostProtocol.ErrorHandshakeFailed;
                throw new InvalidOperationException(
                    $"[{code}] 版本握手失败：{Brief(result.Error, "未知错误")}");
            }
        }

        /// <summary>
        /// 宿主没有重定向标准输出/错误，所以只能根据退出码给出原因，详细信息在宿主日志里。
        /// </summary>
        private static string DescribeProcessExit(Process process)
        {
            try { return DescribeExitCode(process.ExitCode); }
            catch { return "退出原因未知，详见 logs/PluginHost.log"; }
        }

        /// <summary>
        /// 退出码约定与 Shortpad.PluginHost/Program.cs 保持一致。
        /// </summary>
        private static string DescribeExitCode(int exitCode) => exitCode switch
        {
            1 => "宿主参数错误或发生致命异常，详见 logs/PluginHost.log",
            2 => "插件模块加载失败，可能与主程序版本不匹配，详见 logs/PluginHost.log",
            3 => "宿主通信异常，详见 logs/PluginHost.log",
            _ => $"退出码 {exitCode}，详见 logs/PluginHost.log"
        };

        /// <summary>
        /// 单条读循环：解析信封后按 Kind 分发。
        /// 对端关闭（ReadLine 返回 null）时明确退出；反序列化失败仅记录并继续。
        /// </summary>
        private static async Task ReadLoopAsync(PluginHostHandle handle)
        {
            CancellationToken token = handle.ReadLoopToken;

            try
            {
                while (!token.IsCancellationRequested)
                {
                    string? line;
                    try
                    {
                        line = await handle.Reader.ReadLineAsync().ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
                    {
                        break;
                    }

                    if (line == null)
                    {
                        Debug.WriteLine("[ModuleLoader] 插件宿主关闭了管道");
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    HostEnvelope? envelope;
                    try
                    {
                        envelope = JsonSerializer.Deserialize<HostEnvelope>(line);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(
                            $"[ModuleLoader] 反序列化失败: {ex.Message}; raw={Truncate(line, 200)}");
                        continue;
                    }

                    if (envelope == null)
                        continue;

                    try
                    {
                        switch (envelope.Kind)
                        {
                            case MessageKind.Response:
                                DispatchResponse(handle, envelope);
                                break;
                            case MessageKind.Event:
                                DispatchEvent(handle, envelope);
                                break;
                            default:
                                Debug.WriteLine($"[ModuleLoader] 未知消息类型: {envelope.Kind}");
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine(
                            $"[ModuleLoader] 分发消息异常: Kind={envelope.Kind}, RequestId={envelope.RequestId}, ex={ex}");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ModuleLoader] 读循环未预期异常: {ex}");
            }
            finally
            {
                handle.ConnectionLost = true;
                handle.FailAllPending(new IOException("插件宿主连接已断开"));
                try { handle.CancelReadLoop(); } catch { }
            }
        }

        /// <summary>
        /// 响应投递：解析成功则完成对应等待者；解析失败也立即以错误结束等待者，
        /// 避免只能等到超时。未知或过期的 RequestId 记日志后丢弃。
        /// </summary>
        private static void DispatchResponse(PluginHostHandle handle, HostEnvelope envelope)
        {
            HostResult? result = null;
            string? parseError = null;

            try
            {
                result = envelope.Payload?.Deserialize<HostResult>();
                if (result is null)
                    parseError = "响应 payload 为空";
            }
            catch (Exception ex)
            {
                parseError = ex.Message;
            }

            if (result is null)
            {
                string detail = $"响应解析失败: {parseError}";
                Debug.WriteLine(
                    $"[ModuleLoader] {detail}; requestId={envelope.RequestId}; " +
                    $"payloadKind={envelope.Payload?.ValueKind}");

                result = new HostResult(false, detail, HostProtocol.ErrorDeserialize);
            }

            if (!handle.TryCompletePending(envelope.RequestId, result))
            {
                Debug.WriteLine(
                    $"[ModuleLoader] 丢弃过期或未知响应，requestId={envelope.RequestId}");
            }
        }

        /// <summary>事件分发：Toast 走枚举 + 同一 ToastManager 实例</summary>
        private static void DispatchEvent(PluginHostHandle handle, HostEnvelope envelope)
        {
            switch (envelope.Type)
            {
                case "toast":
                    if (envelope.Payload is { } payload)
                    {
                        try
                        {
                            var evt = payload.Deserialize<ToastEvent>();
                            if (evt != null)
                            {
                                handle.Toast.Show(evt.Message, evt.Type);
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"[ModuleLoader] toast 事件解析失败: {ex.Message}");
                        }
                    }
                    break;

                default:
                    Debug.WriteLine($"[ModuleLoader] 未知事件类型: {envelope.Type}");
                    break;
            }
        }

        /// <summary>
        /// 只取错误信息的第一行并限制长度，避免把整段堆栈塞进提示里。
        /// </summary>
        private static string Brief(string? text, string fallback)
        {
            if (string.IsNullOrWhiteSpace(text)) return fallback;

            string first = text.Trim().Split('\n')[0].TrimEnd('\r');
            return first.Length > 200 ? first[..200] + "…" : first;
        }

        /// <summary>
        /// 发送请求并等待响应。
        /// - 生成唯一 RequestId 并登记到等待表
        /// - 读循环按 RequestId 投递响应
        /// - 超时 / 异常时从等待表移除；此后到达的同 ID 响应会被丢弃并记日志
        /// </summary>
        private static HostResult SendCommand(
            PluginHostHandle handle,
            HostCommand command,
            int timeoutMs = CommandTimeoutMs, CancellationToken cancelToken = default,
            Action<HostResult>? lateResult = null)
        {
            if (handle.HasTimedOutCommand)
                throw new TimeoutException("上一次插件操作仍未返回，请先确认执行结果。");
            if (handle.ConnectionLost)
                throw new IOException("插件宿主连接已断开");

            if (handle.Process is not null && IsProcessExited(handle.Process))
                throw new IOException($"插件宿主已退出：{DescribeProcessExit(handle.Process)}");

            string requestId = Guid.NewGuid().ToString("N");
            var tcs = new TaskCompletionSource<HostResult>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            if (!handle.TryRegisterPending(requestId, tcs))
                throw new IOException("插件宿主连接已断开");

            CancellationTokenRegistration cancellation = default;
            bool timedOut = false;
            try
            {
                var envelope = new HostEnvelope(
                    requestId,
                    MessageKind.Request,
                    command.Action,
                    command.Args);

                string line = JsonSerializer.Serialize(envelope);

                lock (handle.WriteLock)
                {
                    if (handle.HasTimedOutCommand)
                        throw new TimeoutException("上一次插件操作仍未返回，请先确认执行结果。");
                    if (handle.ConnectionLost)
                        throw new IOException("插件宿主连接已断开");
                    handle.Writer.WriteLine(line);
                }

                if (cancelToken.CanBeCanceled)
                    cancellation = cancelToken.Register(() => _ = Task.Run(() => SendCancellation(handle, requestId)));

                if (!tcs.Task.Wait(timeoutMs))
                {
                    // 保留等待项直到宿主回复，期间拒绝重复提交。
                    timedOut = true;
                    handle.TrackTimedOutCommand(tcs.Task, command.Action == "plugin-action");
                    if (lateResult is not null) _ = tcs.Task.ContinueWith(t => lateResult(t.Result),
                        TaskContinuationOptions.OnlyOnRanToCompletion);
                    throw new TimeoutException("插件宿主响应超时，操作可能仍在执行，请先确认结果再重试。");
                }

                // GetAwaiter().GetResult() 会解包异常，保持原始类型
                return tcs.Task.GetAwaiter().GetResult();
            }
            catch (AggregateException ae)
            {
                throw ae.InnerException ?? ae;
            }
            finally
            {
                cancellation.Dispose();
                if (!timedOut) handle.RemovePending(requestId);
            }
        }

        // Separate control request, correlated to the pending named action. An ACK is not an outcome.
        private static void SendCancellation(PluginHostHandle handle, string target)
        {
            string id = Guid.NewGuid().ToString("N");
            var tcs = new TaskCompletionSource<HostResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!handle.HasPending(target) || !handle.TryRegisterPending(id, tcs)) return;
            try
            {
                lock (handle.WriteLock)
                {
                    if (!handle.HasPending(target) || handle.ConnectionLost) return;
                    handle.Writer.WriteLine(JsonSerializer.Serialize(new HostEnvelope(id, MessageKind.Request,
                        "cancel-operation", JsonSerializer.SerializeToElement(target))));
                }
                if (tcs.Task.Wait(2000))
                {
                    var response = tcs.Task.GetAwaiter().GetResult();
                    if (handle.HasPending(target))
                        handle.Toast.Show(response.Ok ? "已请求取消，等待插件确认。" : "插件未接受取消请求。", ToastType.Common);
                }
                else if (handle.HasPending(target))
                    handle.Toast.Show("取消请求尚未确认，请等待插件最终结果。", ToastType.Warning);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[ModuleLoader] 取消请求传输失败：{ex.GetType().Name}");
                if (handle.HasPending(target)) handle.Toast.Show("取消请求结果未知。", ToastType.Warning);
            }
            finally { handle.RemovePending(id); }
        }

        private string ResolveHostExecutable()
        {
            if (_hostOverride is not null) return _hostOverride;
            string exeName = HostProtocol.HostExecutableName;
            if (!exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                exeName += ".exe";

            string directPath = Path.Combine(AppContext.BaseDirectory, exeName);
            if (File.Exists(directPath))
            {
                return directPath;
            }

#if DEBUG
            string? debugPath = FindDebugHostExecutable(exeName);
            if (debugPath is not null)
            {
                return debugPath;
            }
#endif

            throw new FileNotFoundException(
                $"未找到插件宿主 {exeName}，请确认它和主程序在同一目录。");
        }

#if DEBUG
        /// <summary>
        /// 开发期查找：到 PluginHost 项目的 bin\Debug 下，遍历所有子目录（不写死 TFM）。
        /// 存在多个候选时，取最近生成的那个。
        /// </summary>
        private static string? FindDebugHostExecutable(string exeName)
        {
            string baseDir = AppContext.BaseDirectory;
            string[] debugBinRoots =
            {
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\..\..\Shortpad.PluginHost\bin\Debug")),
                Path.GetFullPath(Path.Combine(baseDir, @"..\..\..\..\Shortpad.PluginHost\bin\Debug")),
            };

            string? best = null;
            DateTime bestTime = DateTime.MinValue;

            foreach (string root in debugBinRoots)
            {
                if (!Directory.Exists(root)) continue;

                foreach (string tfmDir in Directory.EnumerateDirectories(root))
                {
                    string candidate = Path.Combine(tfmDir, exeName);
                    if (!File.Exists(candidate)) continue;

                    DateTime writeTime = File.GetLastWriteTimeUtc(candidate);
                    if (writeTime > bestTime)
                    {
                        best = candidate;
                        bestTime = writeTime;
                    }
                }
            }

            return best;
        }
#endif

        /// <summary>用于日志的截断，避免把整行原始内容写进日志</summary>
        private static string Truncate(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Length <= maxLength ? text : text[..maxLength] + "…";
        }

        /// <summary>
        /// 宿主句柄。请求等待表 + 写锁 + 读循环取消令牌。
        /// </summary>
        private sealed class PluginHostHandle : IDisposable
        {
            /// <summary>写锁等待上限，超过后放弃获取，避免释放路径被卡死</summary>
            private static readonly TimeSpan WriteLockWaitTimeout = TimeSpan.FromMilliseconds(1000);
            private readonly ConcurrentDictionary<string, TaskCompletionSource<HostResult>> _pending = new();
            private readonly CancellationTokenSource _cts = new();
            /// <summary>
            /// 插件元数据。RequestMetadata 成功后写入一次，之后只读。
            /// 卸载或重建句柄时随句柄一起丢弃。
            /// </summary>
            public ModuleMetadata? Metadata { get; set; }
            private int _disposed;
            private int _timedOutCommands;

            public volatile bool ActionResultUnknown;
            public bool HasPending(string id) => _pending.ContainsKey(id);
            public bool HasTimedOutCommand => Volatile.Read(ref _timedOutCommands) != 0;

            public void TrackTimedOutCommand(Task completion, bool protectUnknown = false)
            {
                Interlocked.Increment(ref _timedOutCommands);
                _ = completion.ContinueWith(t => { if (protectUnknown && !t.IsCompletedSuccessfully) ActionResultUnknown = true; Interlocked.Decrement(ref _timedOutCommands); },
                    CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }

            public PluginHostHandle(
                string modulePath,
                NamedPipeClientStream pipe,
                StreamReader reader,
                StreamWriter writer,
                ToastManager toast)
            {
                ModulePath = modulePath;
                FileTimestamp = File.Exists(modulePath)
                    ? File.GetLastWriteTimeUtc(modulePath)
                    : DateTime.MinValue;
                Pipe = pipe;
                Reader = reader;
                Writer = writer;
                Toast = toast;
            }

            public string ModulePath { get; }
            public DateTime FileTimestamp { get; }
            public Process? Process { get; set; }
            public NamedPipeClientStream Pipe { get; }
            public StreamReader Reader { get; }
            public StreamWriter Writer { get; }
            public ToastManager Toast { get; }

            /// <summary>串行化对同一管道的写入</summary>
            public object WriteLock { get; } = new();

            /// <summary>读循环退出令牌</summary>
            public CancellationToken ReadLoopToken => _cts.Token;

            /// <summary>读循环已结束 / 管道已断开</summary>
            public volatile bool ConnectionLost;

            /// <summary>首次激活成功；只有它意外退出才提示用户</summary>
            public volatile bool Ready;

            public bool TryRegisterPending(string requestId, TaskCompletionSource<HostResult> tcs)
            {
                if (_cts.IsCancellationRequested) return false;
                return _pending.TryAdd(requestId, tcs);
            }

            public bool TryCompletePending(string requestId, HostResult result)
            {
                if (_pending.TryRemove(requestId, out var tcs))
                {
                    tcs.TrySetResult(result);
                    return true;
                }
                return false;
            }

            public void RemovePending(string requestId) => _pending.TryRemove(requestId, out _);

            /// <summary>释放所有等待者，让 SendCommand 立刻得到异常而不是干等超时</summary>
            public void FailAllPending(Exception ex)
            {
                foreach (var key in _pending.Keys)
                {
                    if (_pending.TryRemove(key, out var tcs))
                    {
                        try { tcs.TrySetException(ex); } catch { }
                    }
                }
            }

            public void CancelReadLoop()
            {
                try { _cts.Cancel(); } catch { }
            }

            /// <summary>
            /// 强制释放：先取消读循环并唤醒等待者，再结束进程 / 断开管道，
            /// 让可能阻塞在 WriteLine 上的写入立即失败，然后再获取写锁关闭 Writer。
            /// 幂等：多次调用安全。
            /// </summary>
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

                ConnectionLost = true;
                CancelReadLoop();
                FailAllPending(new ObjectDisposedException(nameof(PluginHostHandle)));

                // 先结束进程并断开管道，使正在阻塞的写入尽快失败，从而释放写锁
                try { Process?.Kill(true); } catch { }
                try { Pipe.Dispose(); } catch { }

                // 带超时获取写锁，作为兜底，避免极端情况下无限等待
                bool locked = Monitor.TryEnter(WriteLock, WriteLockWaitTimeout);
                try
                {
                    try { Writer.Dispose(); } catch { }
                }
                finally
                {
                    if (locked) Monitor.Exit(WriteLock);
                }

                try { Reader.Dispose(); } catch { }
                try { _cts.Dispose(); } catch { }
                try { Process?.Dispose(); } catch { }
            }
        }
    }
}
