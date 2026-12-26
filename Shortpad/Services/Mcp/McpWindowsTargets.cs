using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Shortpad.Contracts.Launching;
using Shortpad.Managers.Platform;
using Shortpad.Services.Search;
using Windows.Management.Deployment;

namespace Shortpad.Services.Mcp;

internal sealed record McpTargetChoice(McpExternalKind Kind, string Key, string Name);

// Grants last for this Shortpad session only. No existing action grants are imported.
internal static class McpWindowsTargets
{
    private static readonly object Gate = new();
    private static readonly HashSet<McpExternalKind> Enabled = [];
    private static readonly Dictionary<(McpExternalKind, string), string> Grants = new();

    internal static bool IsEnabled(McpExternalKind kind) { lock (Gate) return Enabled.Contains(kind); }
    internal static void SetEnabled(McpExternalKind kind, bool enabled)
    { lock (Gate) { if (enabled) Enabled.Add(kind); else Enabled.Remove(kind); } }
    internal static bool HasGrant(McpExternalKind kind, string key)
    { lock (Gate) return Grants.ContainsKey((kind, key)); }
    internal static void ClearGrants() { lock (Gate) Grants.Clear(); }
    internal static void SetGrant(McpExternalTarget target, bool enabled)
    {
        lock (Gate)
        {
            if (enabled) Grants[(target.Kind, target.Key)] = target.Identity;
            else Grants.Remove((target.Kind, target.Key));
        }
    }
    internal static void Revoke(McpExternalKind kind, string key) { lock (Gate) Grants.Remove((kind, key)); }
    internal static bool Authorized(McpExternalTarget target, bool _) 
    { lock (Gate) return Grants.TryGetValue((target.Kind, target.Key), out var identity) && identity == target.Identity; }

    private static string AppKey(ApplicationSearchTargetInfo app) => app.IsUwp
        ? "uwp:" + app.Location : "exe:" + Path.GetFullPath(app.Location).ToUpperInvariant();
    private static string WindowKey(OpenWindowTarget window) => window.Handle.ToString();

    internal static async Task<IReadOnlyList<McpTargetChoice>> Choices(McpExternalKind kind)
    {
        if (kind == McpExternalKind.Window)
            return OpenWindowSearch.Snapshot(default).Select(w => new McpTargetChoice(kind, WindowKey(w), $"{w.Title} · {w.ProcessName}")).ToArray();
        var apps = await WindowsSearchService.GetApplicationsAsync();
        return apps.Where(a => a.IsUwp || (Path.IsPathFullyQualified(a.Location) &&
            string.Equals(Path.GetExtension(a.Location), ".exe", StringComparison.OrdinalIgnoreCase)))
            .Select(a => new McpTargetChoice(kind, AppKey(a), a.Name)).DistinctBy(x => x.Key).ToArray();
    }

    private static string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static McpExternalTarget? AppTarget(ApplicationSearchTargetInfo app)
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
            using var stream = new FileStream(app.Location, FileMode.Open, FileAccess.Read, FileShare.Read);
            string hash = Convert.ToHexString(SHA256.HashData(stream));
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
            return new(McpExternalKind.Window, WindowKey(w), identity, w.Title, w.ProcessName);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or OverflowException) { return null; }
    }
    internal static McpExternalTarget? Read(McpExternalKind kind, string key)
    {
        if (kind == McpExternalKind.Window)
        {
            var w = OpenWindowSearch.Snapshot(default).FirstOrDefault(w => WindowKey(w) == key);
            return w is null ? null : WindowTarget(w);
        }
        var task = WindowsSearchService.GetApplicationsAsync();
        if (!task.IsCompletedSuccessfully) return null;
        var app = task.Result.FirstOrDefault(a => (a.IsUwp || Path.IsPathFullyQualified(a.Location)) && AppKey(a) == key);
        return app is null ? null : AppTarget(app);
    }
    internal static IReadOnlyList<McpExternalTarget> List(McpExternalKind kind, CancellationToken token)
    {
        string[] keys;
        lock (Gate) keys = Grants.Keys.Where(k => k.Item1 == kind).Select(k => k.Item2).ToArray();
        return keys.TakeWhile(_ => !token.IsCancellationRequested).Select(k => Read(kind, k)).OfType<McpExternalTarget>().ToArray();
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
        var app = task.Result.FirstOrDefault(a => (a.IsUwp || Path.IsPathFullyQualified(a.Location)) && AppKey(a) == target.Key);
        if (app is null) return false;
        // Keep the executable open without write/delete sharing through launch.
        using var pin = app.IsUwp ? null : new FileStream(app.Location, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (AppTarget(app)?.Identity != target.Identity || !Authorized(target, true)) return false;
        var result = await new ProcessActionLauncher().LaunchAsync(new LaunchRequest
        { Kind = app.IsUwp ? LaunchKind.OpenUwpApp : LaunchKind.OpenFile, Location = app.Location }, token);
        return result.Success;
    }
}
