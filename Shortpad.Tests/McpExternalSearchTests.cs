using Shortpad.Search;
using Shortpad.Services.Mcp;
using Shortpad.Managers;
using Shortpad.Mcp;
using Shortpad.Mcp.Tools;
using System.Net;
using Xunit;

namespace Shortpad.Tests;

[Collection(SharedDatabaseCollection.Name)]
public sealed class McpExternalSearchTests
{
    [Fact]
    public void WindowIdentityRequiresMatchingProcessStart()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        long start = process.StartTime.ToUniversalTime().Ticks;
        var target = new Shortpad.Platform.Interaction.OpenWindowTarget(42, (uint)process.Id, "窗口", process.ProcessName)
            { ProcessStartUtcTicks = start };
        Assert.NotNull(McpWindowsTargets.WindowTarget(target));
        Assert.Null(McpWindowsTargets.WindowTarget(target with { ProcessStartUtcTicks = null }));
        Assert.Null(McpWindowsTargets.WindowTarget(target with { ProcessStartUtcTicks = start + 1 }));
    }

    [Fact]
    public void SearchFingerprintCacheNeverReplacesFreshExecutionVerification()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".exe");
        try
        {
            System.IO.File.WriteAllText(path, "first");
            var modified = System.IO.File.GetLastWriteTimeUtc(path);
            var cache = new ApplicationFingerprintCache();
            string initial = cache.Get(path, true);
            System.IO.File.WriteAllText(path, "other");
            System.IO.File.SetLastWriteTimeUtc(path, modified);
            Assert.Equal(initial, cache.Get(path, true));
            Assert.NotEqual(initial, cache.Get(path, false));
        }
        finally { System.IO.File.Delete(path); }
    }

    [Fact]
    public async Task ApplicationKeyIsResolvedBeforeIssuingAndRecheckedBeforeRun()
    {
        var listed = new McpExternalTarget(McpExternalKind.Application, "exe:editor", "exe:editor", "Editor");
        var verified = listed with { Identity = "file-hash-v1" };
        int dispatched = 0;
        var session = new McpExternalSearchSession(() => true, _ => true,
            (_, _) => [listed], (_, _) => verified, (_, _) => true,
            (_, _) => { dispatched++; return Task.FromResult(true); });
        var item = Assert.Single(session.Search(ScopedSearchQuery.Parse("# Editor"), 8));
        Assert.True(item.Executable);
        verified = verified with { Identity = "file-hash-v2" };
        Assert.Equal("stale", (await session.Run(item.ActionId, default)).Code);
        Assert.Equal(0, dispatched);
    }

    [Fact]
    public async Task SearchDoesNotIssueIdForReplacedTarget()
    {
        var listed = new McpExternalTarget(McpExternalKind.Window, "key", "old", "Editor");
        var session = new McpExternalSearchSession(() => true, _ => true,
            (_, _) => [listed], (_, _) => listed with { Identity = "new", Name = "Other" },
            (_, _) => true, (_, _) => throw new InvalidOperationException());
        var result = Assert.Single(session.Search(ScopedSearchQuery.Parse("@Editor"), 8));
        Assert.False(result.Executable);
        Assert.Empty(result.ActionId);
        Assert.Equal("invalid_id", (await session.Run(null!, default)).Code);
    }

    [Fact]
    public void AccessModesPersistWithoutAllowingExecutionWhenSearchIsOff()
    {
        Assert.StartsWith(System.IO.Path.GetTempPath(), Shortpad.Helpers.Platform.AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        var kind = McpExternalKind.Application;
        int original = McpWindowsTargets.AccessMode(kind);
        try
        {
            McpWindowsTargets.SetAccess(kind, 1);
            Assert.Equal(1, McpWindowsTargets.AccessMode(kind));
            Assert.False(McpWindowsTargets.Authorized(new(kind, "key", "id", "name"), true));
            McpWindowsTargets.SetAccess(kind, 2);
            McpWindowsTargets.Load();
            Assert.Equal(2, McpWindowsTargets.AccessMode(kind));
            Assert.True(McpWindowsTargets.Authorized(new(kind, "key", "id", "name"), true));
            McpWindowsTargets.SetAccess(kind, 0);
            McpWindowsTargets.Load();
            Assert.Equal(0, McpWindowsTargets.AccessMode(kind));
            Assert.False(McpWindowsTargets.Authorized(new(kind, "key", "id", "name"), true));
        }
        finally { McpWindowsTargets.SetAccess(kind, original); }
    }
    [Fact]
    public async Task ToolsRouteScopedQueriesAndRejectLanWithoutExecuting()
    {
        int calls = 0;
        var target = new McpExternalTarget(McpExternalKind.Application, "internal", "v1", "Browser");
        var external = new McpExternalSearchSession(() => McpRequestOrigin.IsLoopback, _ => true,
            (_, _) => [target], (_, _) => target, (_, _) => true,
            (_, _) => { calls++; return Task.FromResult(true); });
        var tools = new ShortpadSearchTools(new McpActionService(external: external));
        string id;
        using (McpRequestOrigin.Enter(IPAddress.Loopback))
            id = Assert.Single((await tools.Search("#Browser")).Items).ActionId;
        using (McpRequestOrigin.Enter(IPAddress.Parse("192.0.2.1")))
        {
            Assert.Empty((await tools.Search("/app Browser")).Items);
            Assert.Equal("forbidden", (await tools.Run(id, default)).Code);
        }
        using (McpRequestOrigin.Enter(IPAddress.Loopback))
            Assert.Equal("triggered", (await tools.Run(id, default)).Status);
        Assert.Equal(1, calls);
    }
    [Fact]
    public async Task ScopedTargetsRequireLocalExplicitPermissionAndCurrentIdentity()
    {
        bool local = false, enabled = false, discover = true, execute = false;
        long now = 100;
        int indexed = 0, dispatched = 0;
        var target = new McpExternalTarget(McpExternalKind.Window, "private-key", "pid-start-hwnd-v1", "Editor", "process");
        McpExternalTarget? current = target;
        var session = new McpExternalSearchSession(() => local, _ => enabled,
            (_, _) => { indexed++; return [target]; }, (_, _) => current,
            (_, forExecution) => discover && (!forExecution || execute),
            (_, _) => { dispatched++; return Task.FromResult(true); }, () => now);

        var query = ScopedSearchQuery.Parse("＠Editor");
        Assert.Empty(session.Search(query, 8));
        local = true;
        Assert.Empty(session.Search(query, 8));
        enabled = true;
        Assert.Empty(session.Search(ScopedSearchQuery.Parse("Editor"), 8));
        Assert.Equal(0, indexed);
        var discovered = Assert.Single(session.Search(query, 8));
        Assert.False(discovered.Executable);
        Assert.Empty(discovered.ActionId);
        execute = true;
        var id = Assert.Single(session.Search(ScopedSearchQuery.Parse("/win process"), 8)).ActionId;
        Assert.DoesNotContain("private-key", id);
        local = false;
        Assert.Equal("forbidden", (await session.Run(id, default)).Code);
        local = true;
        execute = false;
        Assert.Equal("forbidden", (await session.Run(id, default)).Code);
        execute = true;
        current = target with { Identity = "reused-handle" };
        Assert.Equal("stale", (await session.Run(id, default)).Code);
        current = null;
        Assert.Equal("stale", (await session.Run(id, default)).Code);
        current = target;
        Assert.Equal("triggered", (await session.Run(id, default)).Status);
        now += 30_000;
        Assert.Equal("expired", (await session.Run(id, default)).Code);
        Assert.Equal(1, dispatched);
    }

    [Fact]
    public async Task WindowDiscoveryResolvesOnlyMatchesAndRejectsChangedIdentity()
    {
        var listed = new McpExternalTarget(McpExternalKind.Window, "42", "discovery", "Editor", "process", "discovery");
        var current = listed with { Identity = "verified" };
        int reads = 0;
        var session = new McpExternalSearchSession(() => true, _ => true,
            (_, _) => [listed, new(McpExternalKind.Window, "43", "other", "Unrelated")],
            (_, _) => { reads++; return current; }, (_, _) => true, (_, _) => Task.FromResult(true));
        var hit = Assert.Single(session.Search(ScopedSearchQuery.Parse("@Editor"), 8));
        Assert.True(hit.Executable);
        Assert.Equal(1, reads);
        current = current with { Identity = "changed-verified", DiscoveryIdentity = "changed" };
        Assert.False(Assert.Single(session.Search(ScopedSearchQuery.Parse("@Editor"), 8)).Executable);
        Assert.Equal("stale", (await session.Run(hit.ActionId, default)).Code);
    }

    [Fact]
    public void AppPrefixAndCancellationDoNotEnumerateUnrequestedScopes()
    {
        var kinds = new List<McpExternalKind>();
        var session = new McpExternalSearchSession(() => true, _ => true,
            (kind, _) => { kinds.Add(kind); return [new(kind, "key", "identity", "Browser")]; },
            (_, _) => null, (_, _) => true, (_, _) => Task.FromResult(false));
        Assert.Single(session.Search(ScopedSearchQuery.Parse("＃Browser"), 8));
        Assert.Single(session.Search(ScopedSearchQuery.Parse("/app Browser"), 8));
        Assert.Empty(session.Search(ScopedSearchQuery.Parse("@Editor"), 8, new CancellationToken(true)));
        Assert.Equal(new[] { McpExternalKind.Application, McpExternalKind.Application }, kinds);
    }
}
