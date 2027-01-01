using Shortpad.Managers.Platform;
using Shortpad.Platform.Interaction;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;
using System.Text;
using Shortpad.Contracts.Launching;
using Shortpad.Managers.Platform;
using Shortpad.Services.Search;
using Shortpad.Helpers.Common;
using Windows.Management.Deployment;

namespace Shortpad.Services.Mcp;

// 搜索与执行分别选择启用并持久化。
internal static class McpWindowsTargets
{
    private static readonly object Gate = new();
    private static readonly ApplicationFingerprintCache SearchFingerprints = new();
    private static readonly object PackageGate = new();
    private static Dictionary<string, global::Windows.ApplicationModel.Package> packageIndex = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, HashSet<string>> packageApps = new(StringComparer.OrdinalIgnoreCase);
    private static long packageExpires;
    private static readonly ConditionalWeakTable<object, Dictionary<string, ApplicationSearchTargetInfo>> AppLookup = new();
    private static readonly HashSet<(McpExternalKind, bool)> Enabled = [];
    internal static string Flag(McpExternalKind kind, bool execute) => $"external-{kind}-{(execute ? "execute" : "search")}";
    internal static void Load()
    {
        var flags = (from kind in Enum.GetValues<McpExternalKind>() from execute in new[] { false, true }
            where Database.SettingRepositories.McpPolicyRepository.ReadFlag(Flag(kind, execute))
            select (kind, execute)).ToArray();
        lock (Gate) { Enabled.Clear(); foreach (var flag in flags) Enabled.Add(flag); }
    }
    internal static bool IsEnabled(McpExternalKind kind) { lock (Gate) return Enabled.Contains((kind, false)); }
    internal static bool CanExecute(McpExternalKind kind) { lock (Gate) return Enabled.Contains((kind, true)); }
    internal static int AccessMode(McpExternalKind kind)
    {
        lock (Gate) return !Enabled.Contains((kind, false)) ? 0 : Enabled.Contains((kind, true)) ? 2 : 1;
    }
    internal static void SetAccess(McpExternalKind kind, int mode)
    {
        if (mode is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(mode));
        Database.SettingRepositories.McpPolicyRepository.WriteFlags(new Dictionary<string, bool>
        { [Flag(kind, false)] = mode >= 1, [Flag(kind, true)] = mode == 2 });
        lock (Gate)
        {
            Enabled.Remove((kind, false)); Enabled.Remove((kind, true));
            if (mode >= 1) Enabled.Add((kind, false));
            if (mode == 2) Enabled.Add((kind, true));
        }
        if (kind == McpExternalKind.Application && mode >= 1) _ = WarmApplicationsAsync();
    }

    // 此处只建索引；不要计算可执行文件哈希或启动任何应用。
    internal static async Task WarmApplicationsAsync()
    {
        if (!IsEnabled(McpExternalKind.Application)) return;
        try { await WindowsSearchService.GetApplicationsAsync().ConfigureAwait(false); }
        catch (Exception ex) { AppLog.Error("MCP 应用索引预热失败", ex); }
    }

    private static ApplicationSearchTargetInfo? FindApp(IReadOnlyList<ApplicationSearchTargetInfo> apps, string key)
    {
        var lookup = AppLookup.GetValue(apps, snapshot =>
        {
            var result = new Dictionary<string, ApplicationSearchTargetInfo>(StringComparer.Ordinal);
            foreach (var app in (IReadOnlyList<ApplicationSearchTargetInfo>)snapshot)
                if (app.IsUwp || Path.IsPathFullyQualified(app.Location)) result.TryAdd(AppKey(app), app);
            return result;
        });
        return lookup.GetValueOrDefault(key);
    }
    internal static bool Authorized(McpExternalTarget target, bool execute)
    { lock (Gate) return Enabled.Contains((target.Kind, false)) && (!execute || Enabled.Contains((target.Kind, true))); }

    private static string AppKey(ApplicationSearchTargetInfo app) => app.IsUwp
        ? "uwp:" + app.Location : "exe:" + Path.GetFullPath(app.Location).ToUpperInvariant();
    private static string WindowKey(OpenWindowTarget window) => window.Handle.ToString();
    private static string WindowDiscoveryIdentity(OpenWindowTarget w) =>
        Digest($"{w.Handle}\n{w.ProcessId}\n{w.ProcessStartUtcTicks}\n{w.Title}");

    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string? PackageIdentity(string family, string appId, bool forSearch)
    {
        if (!forSearch)
        {
            var package = new PackageManager().FindPackagesForUser("").FirstOrDefault(p =>
                string.Equals(p.Id.FamilyName, family, StringComparison.OrdinalIgnoreCase));
            return package != null && package.GetAppListEntriesAsync().AsTask().GetAwaiter().GetResult()
                .Any(e => string.Equals(e.AppUserModelId, appId, StringComparison.Ordinal)) ? package.Id.FullName : null;
        }
        lock (PackageGate)
        {
            long now = Environment.TickCount64;
            if (now >= packageExpires)
            {
                packageIndex = new PackageManager().FindPackagesForUser("")
                    .GroupBy(p => p.Id.FamilyName, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                packageApps.Clear();
                packageExpires = now + 15_000;
            }
            if (!packageIndex.TryGetValue(family, out var package)) return null;
            if (!packageApps.TryGetValue(family, out var apps))
            {
                apps = package.GetAppListEntriesAsync().AsTask().GetAwaiter().GetResult()
                    .Select(e => e.AppUserModelId).ToHashSet(StringComparer.Ordinal);
                packageApps[family] = apps;
            }
            return apps.Contains(appId) ? package.Id.FullName : null;
        }
    }
    private static McpExternalTarget? AppTarget(ApplicationSearchTargetInfo app, bool forSearch = false)
    {
        try
        {
            string key = AppKey(app);
            if (app.IsUwp)
            {
                int separator = app.Location.IndexOf('!');
                if (separator <= 0) return null;
                string family = app.Location[..separator];
                string? identity = PackageIdentity(family, app.Location, forSearch);
                return identity is null ? null : new(McpExternalKind.Application, key, Digest(key + "\n" + identity), app.Name);
            }
            if (!Path.IsPathFullyQualified(app.Location) || !string.Equals(Path.GetExtension(app.Location), ".exe", StringComparison.OrdinalIgnoreCase)) return null;
            string hash = SearchFingerprints.Get(app.Location, forSearch);
            return new(McpExternalKind.Application, key, Digest(key + "\n" + hash), app.Name);
        }
        catch (Exception) { return null; }
    }
    internal static McpExternalTarget? WindowTarget(OpenWindowTarget w)
    {
        try
        {
            if (w.ProcessStartUtcTicks is not > 0) return null;
            using var process = Process.GetProcessById(checked((int)w.ProcessId));
            long start = process.StartTime.ToUniversalTime().Ticks;
            if (start != w.ProcessStartUtcTicks) return null;
            string identity = Digest($"{w.Handle}\n{w.ProcessId}\n{start}\n{w.Title}");
            return new(McpExternalKind.Window, WindowKey(w), identity, w.Title, w.ProcessName, WindowDiscoveryIdentity(w));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException) { return null; }
    }
    internal static McpExternalTarget? Read(McpExternalKind kind, string key) => Read(kind, key, false);
    internal static McpExternalTarget? ReadForSearch(McpExternalKind kind, string key) => Read(kind, key, true);

    private static McpExternalTarget? Read(McpExternalKind kind, string key, bool forSearch)
    {
        if (kind == McpExternalKind.Window)
        {
            if (!nint.TryParse(key, out nint handle)) return null;
            var w = OpenWindowSearches.Current.Read(handle);
            return w is null ? null : WindowTarget(w);
        }
        var task = WindowsSearchService.GetApplicationsAsync();
        if (!task.IsCompletedSuccessfully) return null;
        var app = FindApp(task.Result, key);
        return app is null ? null : AppTarget(app, forSearch);
    }
    internal static IReadOnlyList<McpExternalTarget> List(McpExternalKind kind, CancellationToken token)
    {
        if (kind == McpExternalKind.Window)
            return OpenWindowSearches.Current.Snapshot(token).Select(w =>
            {
                string discovery = WindowDiscoveryIdentity(w);
                return new McpExternalTarget(kind, WindowKey(w), discovery, w.Title, w.ProcessName, discovery);
            }).ToArray();
        var task = WindowsSearchService.GetApplicationsAsync();
        var apps = task.WaitAsync(token).GetAwaiter().GetResult();
        return apps.Where(a => a.IsUwp || (Path.IsPathFullyQualified(a.Location) &&
                string.Equals(Path.GetExtension(a.Location), ".exe", StringComparison.OrdinalIgnoreCase)))
            .TakeWhile(_ => !token.IsCancellationRequested)
            .Select(a => new McpExternalTarget(kind, AppKey(a), AppKey(a), a.Name))
            .DistinctBy(t => t.Key).ToArray();
    }
    internal static async Task<bool> Dispatch(McpExternalTarget target, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var current = Read(target.Kind, target.Key);
        if (current is null || current.Identity != target.Identity || !IsEnabled(target.Kind) || !Authorized(current, true)) return false;
        if (target.Kind == McpExternalKind.Window)
        {
            var w = OpenWindowSearches.Current.Snapshot(token).FirstOrDefault(w => WindowKey(w) == target.Key);
            return w is not null && WindowTarget(w)?.Identity == target.Identity && OpenWindowSearches.Current.Activate(w);
        }
        var task = WindowsSearchService.GetApplicationsAsync();
        if (!task.IsCompletedSuccessfully) return false;
        var app = FindApp(task.Result, target.Key);
        if (app is null) return false;
        // 启动期间保持可执行文件句柄打开，且不共享写入/删除权限。
        using var pin = app.IsUwp ? null : new FileStream(app.Location, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (AppTarget(app)?.Identity != target.Identity || !Authorized(target, true)) return false;
        var result = await ActionLaunchers.Current.LaunchAsync(new LaunchRequest
        { Kind = app.IsUwp ? LaunchKind.OpenUwpApp : LaunchKind.OpenFile, Location = app.Location }, token);
        return result.Success;
    }
}
