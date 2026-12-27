using Shortpad.Helpers.Platform;
using System.Windows.Threading;
using Shortpad.Helpers.Common;
using System.Windows.Interop;
using Shortpad.Database.Core;
using Shortpad.Views.Radial;
using System.Windows.Media;
using Shortpad.UI.Media;
using Shortpad.Managers;
using Microsoft.Win32;
using SharpHook.Data;
using System.Windows;
using Shortpad.Input;
using SharpHook;

namespace Shortpad.Services.Radial;

internal enum RadialMouseRoute { Pass, Observed, Activated, Click }

// Receives ordered events from the application's existing hook.
internal sealed class RadialInputHost : IDisposable
{
    private readonly object sync = new();
    private readonly Dispatcher dispatcher;
    private readonly Func<bool> canProcess;
    private RadialHostSession? session;
    private RadialConfiguration? config;
    private HashSet<RadialActionRef> valid = new();
    private IReadOnlyDictionary<RadialActionRef, ImageSource> icons = new Dictionary<RadialActionRef, ImageSource>();
    private WindowContextSnapshot context = new(0, 0, false, null);
    private RadialCoordinateFrame frame;
    private bool active, disposed, blockedUntilUp, escapeOwned, reloadWorkerRunning;
    private readonly RadialReleaseWatchdog releaseWatchdog = new();
    private int key;
    private int pendingKey;
    private RadialPoint pendingOrigin;
    private RadialCoordinateFrame pendingFrame;
    private WindowContextSnapshot? pendingContext;
    private long pendingTime;
    private long topology, generation, reloadGeneration;
    private RadialMenuWindow? window;
    private DispatcherTimer? watchdog;
    private bool previewQueued;
    private RadialUpdate latestPreview;

    internal RadialInputHost(Dispatcher dispatcher, Func<bool> canProcess)
    {
        this.dispatcher = dispatcher;
        this.canProcess = canProcess;
        SystemEvents.DisplaySettingsChanged += DisplayChanged;
    }

    internal static bool IsTrigger(int value) => RadialTriggers.IsSupported(value);
    private static bool Conflicts(int value) => RadialTriggers.Conflicts(value, AppStateManager.OpenMainWindowConditions);
    internal static KeyCode ToHookKey(int virtualKey) =>
        Enum.Parse<KeyCode>("VcF" + (virtualKey - 0x70 + 1));

    // Invalidate immediately; a failed or superseded reload leaves the feature disarmed.
    internal void Reload()
    {
        lock (sync)
        {
            if (disposed) return;
            ++reloadGeneration;
            StopLocked();
            session?.Disarm();
            session = null;
            config = null;
            valid = new();
            icons = new Dictionary<RadialActionRef, ImageSource>();
            if (reloadWorkerRunning) return;
            reloadWorkerRunning = true;
            _ = Task.Run(ReloadLoop);
        }
    }

    // Only one database/icon scan runs at a time. Changes during a scan
    // invalidate it and cause the worker to load the newest generation.
    private void ReloadLoop()
    {
        while (true)
        {
            long request;
            lock (sync)
            {
                if (disposed) { reloadWorkerRunning = false; return; }
                request = reloadGeneration;
            }
            try { LoadGeneration(request); }
            catch (Exception ex) { AppLog.Error("加载轮盘配置失败", ex); }
            lock (sync)
            {
                if (disposed || request == reloadGeneration)
                {
                    reloadWorkerRunning = false;
                    return;
                }
            }
        }
    }

    private bool IsReloadCurrent(long request)
    {
        lock (sync) return !disposed && request == reloadGeneration;
    }

    private void LoadGeneration(long request)
    {
        var store = RadialConfigurationStore.ForCurrentUser();
        var snapshot = store.Load();
        var loaded = snapshot.Configuration;
        var next = loaded with { Scenes = new(loaded.Scenes, StringComparer.OrdinalIgnoreCase) };
        if (!next.Enabled || !IsTrigger(next.TriggerKey) || !IsReloadCurrent(request)) return;
        var db = new ButtonDatabase();
        var bound = next.Global.Concat(next.Scenes.Values.SelectMany(s => s).Select(s => s.Action))
            .OfType<RadialActionRef>().ToHashSet();
        var refs = new HashSet<RadialActionRef>();
        var loadedIcons = new Dictionary<RadialActionRef, ImageSource>();
        foreach (var x in db.GetAllButtons().Where(x => x.Data.ActionType != null))
        {
            if (!IsReloadCurrent(request)) return;
            var reference = new RadialActionRef(x.TableName, x.Data.ButtonID,
                RadialLayoutResolver.Fingerprint(x.Data), x.Data.Title);
            refs.Add(reference);
            if (bound.Contains(reference)) loadedIcons[reference] = LoadRadialIcon(x.Data.ImagePath);
        }
        var cleaned = RadialLayoutResolver.RemoveInvalid(next, refs.Contains);
        if (!ReferenceEquals(cleaned, next))
        {
            try { next = store.Save(cleaned, snapshot.ETag).Configuration; }
            catch (InvalidOperationException)
            {
                Reload();
                return;
            }
            catch (Exception ex)
            {
                // Continue with safe empty slots even if the cleanup cannot be saved.
                AppLog.Error("保存轮盘失效动作清理结果失败", ex);
                next = cleaned;
            }
        }
        lock (sync)
        {
            if (disposed || request != reloadGeneration) return;
            config = next;
            blockedUntilUp = RadialDesktop.IsDown(RadialTriggers.VirtualKey(next.TriggerKey));
            valid = refs;
            icons = loadedIcons;
            var created = new RadialHostSession(IsValid, layout =>
                RadialWindowsActions.CreateGate(layout, ReadExecution, IsValid, dispatcher));
            if (created.Arm(next, false)) session = created;
        }
    }

    private static ImageSource LoadRadialIcon(string? path)
    {
        if (LegacyIconMap.TryResolve(path, out var legacy)) return legacy!;
        if (!string.IsNullOrWhiteSpace(path) && !path.StartsWith(new string((char)92, 2), StringComparison.Ordinal)
            && System.IO.Path.IsPathFullyQualified(path))
        {
            try
            {
                if (System.IO.File.Exists(path)) return ButtonManager.LoadIconSource(path, 32);
            }
            catch { }
        }
        return LucideIcons.File;
    }

    private bool IsValid(RadialActionRef action)
    {
        lock (sync) return !disposed && valid.Contains(action);
    }

    private RadialExecutionContext ReadExecution()
    {
        lock (sync)
        {
            var current = ReadContext();
            return new(current.Revision, current.WindowIdentity, current.Allowed);
        }
    }

    private WindowContextSnapshot ReadContext(string? gestureScene = null)
    {
        long revision = config?.Revision ?? -1;
        try
        {
            if (disposed || AppStateManager.Pause || !canProcess()) return new(0, revision, false, null);
            var hwnd = WindowHelper.GetCurrentForegroundWindow();
            long identity = RadialDesktop.WindowIdentity(hwnd);
            var process = ProcessIdentityHelper.FromWindow(hwnd);
            if (identity == 0 || identity != RadialDesktop.ForegroundIdentity() || !process.HasPath ||
                AppStateManager.BlacklistRules.IsBlacklisted(process))
                return new(identity, revision, false, null);
            // Keep the scene captured at the start of a gesture while the pointer
            // moves across the wheel. Foreground identity is still checked above.
            string? captured = gestureScene ?? (active ? context.Scene : pendingKey != 0 ? pendingContext?.Scene : null);
            string scene = captured ?? (ProcessSceneIndex.TryMatch(process.Name, ProcessSceneIndex.NormalizeProcessPath(process.ExePath))
                ? process.Name : WindowHelper.IsMouseOnTaskbar() ? "taskbar" : WindowHelper.IsMouseOnDesktop() ? "desktop" : "");
            return new(identity, revision, true, scene);
        }
        catch { return new(0, revision, false, null); }
    }

    internal bool Key(KeyboardHookEventArgs e, bool down)
    {
        if (e.IsEventSimulated) return false;
        lock (sync)
        {
            var code = e.Data.KeyCode;
            if (code == KeyCode.VcEscape && escapeOwned)
            {
                if (!down) escapeOwned = false;
                return true;
            }
            if (disposed || session == null || config == null) return false;
            bool trigger = RadialTriggers.IsFunction(config.TriggerKey) && code == ToHookKey(config.TriggerKey);
            if (!trigger)
            {
                if (down) ClearPending();
                if (active && down && RadialDesktop.TryCursor(out var cursor))
                {
                    CancelLocked(cursor);
                    if (code == KeyCode.VcEscape) { escapeOwned = true; return true; }
                }
                return false;
            }
            if ((e.RawEvent.Mask & (EventMask.Ctrl | EventMask.Alt | EventMask.Shift | EventMask.Meta)) != 0 && down)
                return false;
            if (down)
            {
                if (!RadialDesktop.TryCursor(out var point)) return false;
                Prepare(config.TriggerKey, point);
                return pendingKey == config.TriggerKey || active;
            }
            if (pendingKey == config.TriggerKey) { ClearPending(); return true; }
            return Trigger(false);
        }
    }

    internal RadialMouseRoute MouseButton(MouseHookEventArgs e, bool down)
    {
        if (e.IsEventSimulated) return RadialMouseRoute.Pass;
        lock (sync)
        {
            if (disposed || session == null || config == null) return RadialMouseRoute.Pass;
            int button = RadialTriggers.FromMouse(e.Data.Button);
            if (button == 0 || button != config.TriggerKey)
            {
                if (down) ClearPending();
                if (active && down && RadialDesktop.TryCursor(out var cursor)) CancelLocked(cursor);
                return RadialMouseRoute.Pass;
            }
            if (down && (e.RawEvent.Mask & (EventMask.Ctrl | EventMask.Alt | EventMask.Shift | EventMask.Meta)) != 0)
                return RadialMouseRoute.Pass;
            var point = new RadialPoint(e.Data.X, e.Data.Y);
            if (down)
            {
                if (active) return RadialMouseRoute.Observed;
                Prepare(button, point);
                // The adapter owns suppressible buttons until release. A short
                // click is replayed as a complete native down/up pair.
                return pendingKey == button ? RadialMouseRoute.Observed : RadialMouseRoute.Pass;
            }
            if (pendingKey == button) { ClearPending(); return RadialMouseRoute.Click; }
            return Trigger(false, point) ? RadialMouseRoute.Activated : RadialMouseRoute.Pass;
        }
    }

    private void ClearPending()
    {
        pendingKey = 0;
        pendingContext = null;
    }

    private void Prepare(int trigger, RadialPoint point)
    {
        if (active || pendingKey == trigger || blockedUntilUp || config == null ||
            Conflicts(trigger) || !RadialDesktop.TryFrame(point, topology, out var coordinates)) return;
        var current = ReadContext();
        if (!current.Allowed) return;
        pendingKey = trigger;
        pendingOrigin = point;
        pendingFrame = coordinates;
        pendingContext = current;
        pendingTime = Environment.TickCount64;
    }

    internal static double ActivationRadius(RadialConfiguration config) =>
        Math.Max(config.Options.DeadZone, RadialGeometry.CenterRadius * config.Diameter / RadialGeometry.ReferenceDiameter);

    internal static bool HasMovedOutsideCenter(RadialConfiguration config, RadialCoordinateFrame origin, RadialPoint point) =>
        origin.TryRelativeDip(point, out var relative) &&
        RadialMenuHitTest.TryDistance(default, relative, out var distance) && distance > ActivationRadius(config);

    // Called under sync, after identifying the configured physical trigger.
    private bool Trigger(bool down, RadialPoint? mouseEventPoint = null, string? gestureScene = null)
    {
        if (session == null || config == null) return false;
        if (blockedUntilUp)
        {
            if (!down) blockedUntilUp = false;
            return false;
        }
        RadialPoint point;
        if (mouseEventPoint is { } eventPoint) point = eventPoint;
        else if (!RadialDesktop.TryCursor(out point)) { StopLocked(); return false; }
        if (down)
        {
            if (active) return true;
            if (Conflicts(config.TriggerKey) || !RadialDesktop.TryFrame(point, topology, out frame)) return false;
            context = ReadContext(gestureScene);
            var result = session.Begin(new(InputEdge.Down, config.TriggerKey, point, Environment.TickCount64),
                frame, context, false);
            if (result.Update.Status != RadialStatus.Tracking) return false;
            active = true;
            latestPreview = result.Update;
            releaseWatchdog.Reset();
            key = config.TriggerKey;
            long gesture = ++generation;
            var layout = RadialLayoutResolver.Resolve(config.Revision, context.WindowIdentity, config.Global,
                config.Scenes.GetValueOrDefault(context.Scene ?? ""), IsValid, config.Scenes.GetValueOrDefault("common"));
            double diameter = config.Diameter, fontSize = config.FontSize;
            dispatcher.BeginInvoke(() => Show(gesture, result.Update.Token, layout, point, diameter, fontSize));
            return true;
        }

        if (!active) return false;
        var current = ReadContext();
        releaseWatchdog.Reset();
        var release = session.Route(new(InputEdge.Up, key, point, Environment.TickCount64),
            current, config.Revision, topology, Conflicts(config.TriggerKey));
        active = false;
        ++generation;
        CloseVisual();
        if (release.Update.Status == RadialStatus.Committed)
            _ = Commit(session, release.Update);
        return true;
    }

    private static async Task Commit(RadialHostSession host, RadialUpdate update)
    {
        try { if (!await host.CommitAsync(update)) AppLog.Warn("轮盘释放已命中，但执行校验未通过。"); }
        catch (Exception ex) { AppLog.Error("执行轮盘动作失败", ex); }
    }

    internal void Move(MouseHookEventArgs e)
    {
        if (e.IsEventSimulated) return;
        lock (sync)
        {
            if (!active && pendingKey != 0 && session != null && config != null)
            {
                var pendingPoint = new RadialPoint(e.Data.X, e.Data.Y);
                if (Environment.TickCount64 - pendingTime >= config.Options.MaxAgeMs ||
                    pendingFrame.TopologyRevision != topology)
                {
                    ClearPending();
                    return;
                }
                if (!HasMovedOutsideCenter(config, pendingFrame, pendingPoint)) return;
                int trigger = pendingKey;
                var origin = pendingOrigin;
                var expected = pendingContext;
                ClearPending();
                if (trigger != config.TriggerKey || expected == null || ReadContext(expected.Scene) != expected ||
                    !Trigger(true, origin, expected.Scene)) return;
            }
            if (!active || session == null || config == null) return;
            var point = new RadialPoint(e.Data.X, e.Data.Y);
            var current = context with { Allowed = RadialDesktop.ForegroundIdentity() == context.WindowIdentity };
            var update = session.Route(new(InputEdge.Move, 0, point, Environment.TickCount64),
                current, config.Revision, topology, Conflicts(config.TriggerKey)).Update;
            if (update.Status == RadialStatus.Cancelled) { ++generation; CloseVisual(); return; }
            if (update.Status == RadialStatus.Tracking)
            {
                latestPreview = update;
                if (!previewQueued)
                {
                    previewQueued = true;
                    long gesture = generation;
                    dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                    {
                        lock (sync)
                        {
                            previewQueued = false;
                            if (active && generation == gesture) window?.Preview(latestPreview);
                        }
                    });
                }
            }
        }
    }

    private void Show(long gesture, long token, RadialLayout layout, RadialPoint origin, double diameter, double fontSize)
    {
        lock (sync)
        {
            if (!active || gesture != generation || disposed) return;
            try
            {
                window?.Close();
                var currentIcons = icons;
                window = new RadialMenuWindow(token, layout, new Point(0, 0), diameter, fontSize,
                    action => currentIcons.GetValueOrDefault(action));
                var hwnd = new WindowInteropHelper(window).EnsureHandle();
                RadialDesktop.MakeNonActivating(hwnd);
                int width = (int)Math.Ceiling(diameter * frame.DpiX / 96);
                int height = (int)Math.Ceiling(diameter * frame.DpiY / 96);
                if (!RadialDesktop.SetWindowPos(hwnd, -1, (int)origin.X - width / 2,
                    (int)origin.Y - height / 2, width, height, 0x0010 | 0x0004))
                    throw new InvalidOperationException("无法定位轮盘。");
                window.Show();
                window.Preview(latestPreview);
                RadialDesktop.SetWindowPos(hwnd, -1, (int)origin.X - width / 2,
                    (int)origin.Y - height / 2, width, height, 0x0010 | 0x0004);
                watchdog ??= new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Input, Watch, dispatcher);
                watchdog.Start();
            }
            catch (Exception ex)
            {
                AppLog.Error("显示轮盘失败", ex);
                if (RadialDesktop.TryCursor(out var p)) CancelLocked(p);
                CloseVisual();
            }
        }
    }

    private void Watch(object? sender, EventArgs e)
    {
        lock (sync)
        {
            if (!active || session == null || config == null) { CloseVisual(); return; }
            if (!RadialDesktop.TryCursor(out var point)) { StopLocked(); return; }
            // Suppressed mouse downs need not appear in GetAsyncKeyState.
            bool isDown = key is RadialTriggers.Right or RadialTriggers.X1 or RadialTriggers.X2 ||
                RadialDesktop.IsDown(RadialTriggers.VirtualKey(key));
            if (releaseWatchdog.Observe(isDown, Environment.TickCount64))
            {
                // Lost release after a grace period: cancel only, never synthesize execution.
                session.ResetAfterVerifiedTriggerUp();
                active = false;
                ++generation;
                CloseVisual();
                return;
            }
            if (!isDown) return; // The real release event may already be queued by the hook.
            bool sameFrame = RadialDesktop.TryFrame(frame.PhysicalOrigin, topology, out var now) &&
                now.DpiX == frame.DpiX && now.DpiY == frame.DpiY;
            var current = context with { Allowed = sameFrame && ReadContext() == context };
            var update = session.Route(new(InputEdge.Tick, 0, point, Environment.TickCount64),
                current, config.Revision, topology, Conflicts(config.TriggerKey)).Update;
            if (update.Status == RadialStatus.Cancelled) { ++generation; CloseVisual(); }
        }
    }

    private void CancelLocked(RadialPoint point)
    {
        if (active && session != null && config != null)
            session.Route(new(InputEdge.Cancel, 0, point, Environment.TickCount64),
                context, config.Revision, topology, false);
        ++generation;
        CloseVisual();
    }

    private void CloseVisual()
    {
        long closing = generation;
        dispatcher.BeginInvoke(() =>
        {
            lock (sync)
            {
                if (generation != closing) return;
                if (!active) watchdog?.Stop();
                window?.Close();
                window = null;
            }
        });
    }

    private void StopLocked()
    {
        ClearPending();
        session?.Disarm();
        session?.ResetAfterVerifiedTriggerUp();
        active = false;
        escapeOwned = false;
        ++generation;
        CloseVisual();
    }

    internal void Suspend()
    {
        lock (sync) StopLocked();
    }

    private void DisplayChanged(object? sender, EventArgs e)
    {
        lock (sync) { topology++; if (active && RadialDesktop.TryCursor(out var p)) CancelLocked(p); }
    }

    public void Dispose()
    {
        lock (sync)
        {
            disposed = true;
            ++reloadGeneration;
            StopLocked();
            session = null;
            config = null;
        }
        SystemEvents.DisplaySettingsChanged -= DisplayChanged;
    }
}
