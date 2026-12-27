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

// Search and execution are independently opt-in and persisted.
internal static class McpWindowsTargets
{
    private static readonly object Gate = new();
    private static readonly ApplicationFingerprintCache SearchFingerprints = new();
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

    // Index only; do not hash executables or start any applications here.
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
        Digest($"{w.Handle}\n{w.ProcessId}\n{w.Title}");

    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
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
                var package = new PackageManager().FindPackagesForUser("").FirstOrDefault(p =>
                    string.Equals(p.Id.FamilyName, family, StringComparison.OrdinalIgnoreCase));
                if (package is null || !package.GetAppListEntriesAsync().AsTask().GetAwaiter().GetResult()
                    .Any(e => string.Equals(e.AppUserModelId, app.Location, StringComparison.Ordinal))) return null;
                return new(McpExternalKind.Application, key, Digest(key + "\n" + package.Id.FullName), app.Name);
            }
            if (!Path.IsPathFullyQualified(app.Location) || !string.Equals(Path.GetExtension(app.Location), ".exe", StringComparison.OrdinalIgnoreCase)) return null;
            string hash = SearchFingerprints.Get(app.Location, forSearch);
            return new(McpExternalKind.Application, key, Digest(key + "\n" + hash), app.Name);
        }
        catch (Exception) { return null; }
    }
    private static McpExternalTarget? WindowTarget(OpenWindowTarget w)
    {
        try
        {
            using var process = Process.GetProcessById(checked((int)w.ProcessId));
            string identity = Digest($"{w.Handle}\n{w.ProcessId}\n{process.StartTime.ToUniversalTime().Ticks}\n{w.Title}");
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
            var w = OpenWindowSearch.Snapshot(default).FirstOrDefault(w => WindowKey(w) == key);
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
            return OpenWindowSearch.Snapshot(token).Select(w =>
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
            var w = OpenWindowSearch.Snapshot(token).FirstOrDefault(w => WindowKey(w) == target.Key);
            return w is not null && WindowTarget(w)?.Identity == target.Identity && OpenWindowSearch.Activate(w);
        }
        var task = WindowsSearchService.GetApplicationsAsync();
        if (!task.IsCompletedSuccessfully) return false;
        var app = FindApp(task.Result, target.Key);
        if (app is null) return false;
        // Keep the executable open without write/delete sharing through launch.
        using var pin = app.IsUwp ? null : new FileStream(app.Location, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (AppTarget(app)?.Identity != target.Identity || !Authorized(target, true)) return false;
        var result = await new ProcessActionLauncher().LaunchAsync(new LaunchRequest
        { Kind = app.IsUwp ? LaunchKind.OpenUwpApp : LaunchKind.OpenFile, Location = app.Location }, token);
        return result.Success;
    }
}
