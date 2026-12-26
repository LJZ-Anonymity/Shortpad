using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using SharpHook;
using SharpHook.Data;
using Shortpad.Database.Core;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.Common;
using Shortpad.Input;
using Shortpad.Managers;
using Shortpad.Views.Radial;

namespace Shortpad.Services.Radial;

// Receives ordered events from the application's existing hook. No OS events are suppressed.
internal sealed class RadialInputHost : IDisposable
{
    private readonly object sync = new();
    private readonly Dispatcher dispatcher;
    private readonly Func<bool> canProcess;
    private RadialHostSession? session;
    private RadialConfiguration? config;
    private HashSet<RadialActionRef> valid = new();
    private WindowContextSnapshot context = new(0, 0, false, null);
    private RadialCoordinateFrame frame;
    private bool active, disposed, blockedUntilUp, escapeOwned;
    private RadialPoint lastPoint;
    private int key;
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

    internal static bool IsTrigger(int virtualKey) => virtualKey is >= 0x7C and <= 0x87;
    internal static KeyCode ToHookKey(int virtualKey) =>
        Enum.Parse<KeyCode>("VcF" + (virtualKey - 0x70 + 1));

    // Invalidate immediately; a failed or superseded reload leaves the feature disarmed.
    internal void Reload()
    {
        long request;
        lock (sync)
        {
            if (disposed) return;
            request = ++reloadGeneration;
            StopLocked();
            session?.Disarm();
            session = null;
            config = null;
            valid = new();
        }
        _ = Task.Run(() =>
        {
            try
            {
                var loaded = RadialConfigurationStore.ForCurrentUser().Load().Configuration;
                var next = loaded with { Scenes = new(loaded.Scenes, StringComparer.OrdinalIgnoreCase) };
                if (!next.Enabled || !IsTrigger(next.TriggerKey)) return;
                using var db = new ButtonDatabase();
                var refs = db.GetAllButtons().Where(x => x.Data.ActionType != null)
                    .Select(x => new RadialActionRef(x.TableName, x.Data.ButtonID,
                        RadialLayoutResolver.Fingerprint(x.Data), x.Data.Title)).ToHashSet();
                lock (sync)
                {
                    if (disposed || request != reloadGeneration) return;
                    config = next;
                    blockedUntilUp = RadialDesktop.IsDown(next.TriggerKey);
                    valid = refs;
                    var created = new RadialHostSession(IsValid, layout =>
                        RadialWindowsActions.CreateGate(layout, ReadExecution, IsValid, dispatcher));
                    if (created.Arm(next, false)) session = created;
                }
            }
            catch (Exception ex) { AppLog.Error("加载轮盘配置失败", ex); }
        });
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

    private WindowContextSnapshot ReadContext()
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
            string scene = ProcessSceneIndex.TryMatch(process.Name, ProcessSceneIndex.NormalizeProcessPath(process.ExePath))
                ? process.Name : "";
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
            bool trigger = code == ToHookKey(config.TriggerKey);
            if (!trigger)
            {
                if (active && down && RadialDesktop.TryCursor(out var cursor))
                {
                    CancelLocked(cursor);
                    if (code == KeyCode.VcEscape) { escapeOwned = true; return true; }
                }
                return false;
            }
            if (trigger && blockedUntilUp)
            {
                if (!down) blockedUntilUp = false;
                return false;
            }
            if (!RadialDesktop.TryCursor(out var point)) { StopLocked(); return trigger && active; }
            if (down)
            {
                if (active) return true;
                // Independent function keys only, without modifier chords.
                if ((e.RawEvent.Mask & (EventMask.Ctrl | EventMask.Alt | EventMask.Shift | EventMask.Meta)) != 0 ||
                    !RadialDesktop.TryFrame(point, topology, out frame)) return false;
                context = ReadContext();
                var result = session.Begin(new(InputEdge.Down, config.TriggerKey, point, Environment.TickCount64),
                    frame, context, false);
                if (result.Update.Status != RadialStatus.Tracking) return false;
                active = true;
                lastPoint = point;
                key = config.TriggerKey;
                long gesture = ++generation;
                var layout = new RadialLayout(config.Revision, context.WindowIdentity,
                    RadialLayoutResolver.Resolve(config.Revision, context.WindowIdentity, config.Global,
                        config.Scenes.GetValueOrDefault(context.Scene ?? ""), IsValid).Slots);
                dispatcher.BeginInvoke(() => Show(gesture, result.Update.Token, layout, point));
                return true;
            }

            if (!active) return false;
            var current = ReadContext();
            var release = session.Route(new(InputEdge.Up, key, lastPoint, Environment.TickCount64),
                current, config.Revision, topology, false);
            active = false;
            ++generation;
            CloseVisual();
            // The gate consumes the token synchronously before its first await.
            if (release.Update.Status == RadialStatus.Committed)
                _ = Commit(session, release.Update);
            return true;
        }
    }

    private static async Task Commit(RadialHostSession host, RadialUpdate update)
    {
        try { await host.CommitAsync(update); }
        catch (Exception ex) { AppLog.Error("执行轮盘动作失败", ex); }
    }

    internal void Move(MouseHookEventArgs e)
    {
        if (e.IsEventSimulated) return;
        lock (sync)
        {
            if (!active || session == null || config == null) return;
            var point = new RadialPoint(e.Data.X, e.Data.Y);
            lastPoint = point;
            var current = context with { Allowed = RadialDesktop.ForegroundIdentity() == context.WindowIdentity };
            var update = session.Route(new(InputEdge.Move, 0, point, Environment.TickCount64),
                current, config.Revision, topology, false).Update;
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

    private void Show(long gesture, long token, RadialLayout layout, RadialPoint origin)
    {
        lock (sync)
        {
            if (!active || gesture != generation || disposed) return;
            try
            {
                window?.Close();
                window = new RadialMenuWindow(token, layout, new Point(0, 0));
                var hwnd = new WindowInteropHelper(window).EnsureHandle();
                int width = (int)Math.Ceiling(RadialMenuSurface.SizeDip * frame.DpiX / 96);
                int height = (int)Math.Ceiling(RadialMenuSurface.SizeDip * frame.DpiY / 96);
                if (!RadialDesktop.SetWindowPos(hwnd, -1, (int)origin.X - width / 2,
                    (int)origin.Y - height / 2, width, height, 0x0010 | 0x0004))
                    throw new InvalidOperationException("无法定位轮盘。");
                window.Show();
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
            if (!RadialDesktop.IsDown(key))
            {
                // A missed release must never execute an action.
                session.ResetAfterVerifiedTriggerUp();
                active = false;
                ++generation;
                CloseVisual();
                return;
            }
            bool sameFrame = RadialDesktop.TryFrame(frame.PhysicalOrigin, topology, out var now) &&
                now.DpiX == frame.DpiX && now.DpiY == frame.DpiY;
            var current = context with { Allowed = sameFrame && ReadContext() == context };
            var update = session.Route(new(InputEdge.Tick, 0, point, Environment.TickCount64),
                current, config.Revision, topology, false).Update;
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
