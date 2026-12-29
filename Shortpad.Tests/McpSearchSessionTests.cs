using Shortpad.Contracts.Mcp;
using Shortpad.Contracts.Models;
using Shortpad.Mcp.Tools;
using ModelContextProtocol.Server;
using Xunit;

namespace Shortpad.Tests;

public sealed class McpSearchSessionTests
{
    private sealed class Fake : IMcpActionService, IMcpSearchSession
    {
        public IReadOnlyList<ActionInfo> SearchByName(string keyword) => [];
        public ActionInfo? GetById(int buttonId, string tableName) => null;
        public Task<ActionRunResult> RunAsync(int buttonId, string tableName) => throw new NotSupportedException();
        public IReadOnlyList<McpSearchItem> Search(string query, int limit = 8) => [new("id", query, "OpenWebsite", true)];
        public Task<McpCommandResult> Run(string actionId, CancellationToken cancellationToken) =>
            Task.FromResult(new McpCommandResult("triggered", "ok", ""));
    }

    [Fact]
    public async Task ToolSchemasAndCallsUseStructuredResults()
    {
        var tools = new ShortpadSearchTools(new Fake());
        var search = McpServerTool.Create(typeof(ShortpadSearchTools).GetMethod(nameof(tools.Search))!, tools);
        var run = McpServerTool.Create(typeof(ShortpadSearchTools).GetMethod(nameof(tools.Run))!, tools);
        Assert.Equal("shortpad_search", search.ProtocolTool.Name);
        Assert.Equal("shortpad_run", run.ProtocolTool.Name);
        Assert.Contains("短关键词", search.ProtocolTool.Description);
        Assert.Contains("无需重复搜索", run.ProtocolTool.Description);
        Assert.Contains("仍有效", run.ProtocolTool.InputSchema.GetProperty("properties").GetProperty("actionId").GetProperty("description").GetString());
        Assert.Contains("权限", search.ProtocolTool.Description);
        Assert.Contains("短关键词", search.ProtocolTool.InputSchema.GetProperty("properties").GetProperty("query").GetProperty("description").GetString());
        Assert.Contains("triggered", run.ProtocolTool.Description);
        Assert.NotNull(search.ProtocolTool.OutputSchema);
        Assert.NotNull(run.ProtocolTool.OutputSchema);
        Assert.Equal("id", Assert.Single((await tools.Search("test")).Items).ActionId);
        Assert.Equal("triggered", (await tools.Run("id", default)).Status);
    }
    private static McpActionSnapshot Item(int id, string title, bool allowed = true) =>
        new(new ActionInfo(id, title, "_global", ActionType.OpenWebsite), "v1", allowed);

    [Fact]
    public void SearchSupportsInitialsAndStopsVerifyingAfterLimit()
    {
        int inspected = 0;
        IEnumerable<McpActionSnapshot> Candidates(string query, CancellationToken token)
        {
            Assert.Equal("vsc", query);
            foreach (var item in new[] { Item(1, "Visual Studio Code", false), Item(2, "Visual Studio Code"), Item(3, "Visual Studio Code") })
            { token.ThrowIfCancellationRequested(); inspected++; yield return item; }
        }
        Assert.True(McpSearchSession.MatchScore("Visual Studio Code", "vsc") >= 0);
        var session = new McpSearchSession(() => [], (_, _) => null, (_, _) => throw new Exception(),
            orderedCandidates: Candidates);
        Assert.Single(session.Search("vsc", 1));
        Assert.Equal(2, inspected);
        Assert.ThrowsAny<OperationCanceledException>(() => session.Search("vsc", 1, new CancellationToken(true)));
    }

    [Fact]
    public async Task ToolRejectsCancelledOrOversizedSearch()
    {
        var tools = new ShortpadSearchTools(new Fake());
        Assert.Equal("cancelled", (await tools.Search("test", cancellationToken: new CancellationToken(true))).Code);
        Assert.Equal("invalid_query", (await tools.Search(new string('a', 257))).Code);
    }

    [Fact]
    public void SearchReturnsOnlyBoundedUserDescriptionForAllowedActions()
    {
        var described = Item(1, "Browser") with { Description = "  用于工作浏览\n" + new string('a', 300) };
        var empty = Item(2, "Browser other");
        var denied = Item(3, "Browser private", false) with { Description = "private" };
        var session = new McpSearchSession(() => [described, empty, denied], (_, _) => null,
            (_, _) => throw new Exception("Search must not execute"));
        var results = session.Search("Browser");
        Assert.Equal(2, results.Count);
        Assert.Equal(240, results[0].Description!.Length);
        Assert.DoesNotContain('\n', results[0].Description!);
        Assert.Null(results[1].Description);
        string json = System.Text.Json.JsonSerializer.Serialize(results[1]);
        Assert.DoesNotContain("Description", json);
        Assert.Null(McpSearchSession.BoundDescription(" \r\n "));
    }

    [Fact]
    public void SearchUsesQueryAwareSnapshotSource()
    {
        string? requested = null;
        var session = new McpSearchSession(() => throw new Exception("Unfiltered source must not run"),
            (_, _) => null, (_, _) => throw new Exception("Search must not execute"),
            searchList: query => { requested = query; return [Item(1, "Browser")]; });
        Assert.Single(session.Search(" Browser "));
        Assert.Equal("Browser", requested);
    }

    [Fact]
    public void SearchRanksLimitsAndSeparatesDuplicateNames()
    {
        var items = new[] { Item(3, "Open GitHub"), Item(2, "GitHub"), Item(1, "GitHub"), Item(4, "GitHub secret", false) };
        var session = new McpSearchSession(() => items, (_, _) => null,
            (_, _) => throw new Exception("Search must not execute"));
        var found = session.Search("github", 2);
        Assert.Equal(2, found.Count);
        Assert.All(found, x => Assert.Equal("GitHub", x.Name));
        Assert.NotEqual(found[0].ActionId, found[1].ActionId);
        Assert.Empty(session.Search("missing"));
        Assert.Empty(session.Search(" "));
    }

    [Fact]
    public async Task RejectsForgedChangedDeletedForbiddenAndCancelled()
    {
        var original = Item(1, "GitHub");
        McpActionSnapshot? current = original;
        int executions = 0;
        var session = new McpSearchSession(() => [original], (_, _) => current,
            (_, _) => { executions++; return Task.FromResult(new McpCommandResult("triggered", "ok", "")); });
        string id = session.Search("GitHub")[0].ActionId;
        Assert.Equal("invalid_id", (await session.Run("fake", default)).Code);
        current = original with { Fingerprint = "v2" };
        Assert.Equal("stale", (await session.Run(id, default)).Code);
        current = null;
        Assert.Equal("stale", (await session.Run(id, default)).Code);
        current = original with { Allowed = false };
        Assert.Equal("forbidden", (await session.Run(id, default)).Code);
        current = original;
        Assert.Equal("cancelled", (await session.Run(id, new CancellationToken(true))).Code);
        Assert.Equal(0, executions);
        Assert.Equal("triggered", (await session.Run(id, default)).Status);
        Assert.Equal(1, executions);
    }

    [Fact]
    public async Task ExpiredHandleCannotExecute()
    {
        long now = 0;
        var item = Item(1, "test");
        var session = new McpSearchSession(() => [item], (_, _) => item,
            (_, _) => throw new Exception("Must not execute"), () => now);
        string id = session.Search("test")[0].ActionId;
        now = 300_000;
        Assert.Equal("expired", (await session.Run(id, default)).Code);
    }

    [Fact]
    public async Task CapacityEvictsOldestHandlesWithoutClearingNewerOnes()
    {
        long now = 0;
        var item = Item(1, "test");
        var session = new McpSearchSession(() => Enumerable.Repeat(item, 50).ToArray(), (_, _) => item,
            (_, _) => Task.FromResult(new McpCommandResult("triggered", "ok", "")), () => now);
        string oldest = session.Search("test", 50)[0].ActionId;
        now++;
        string newer = session.Search("test", 50)[^1].ActionId;
        for (int i = 0; i < 40; i++) { now++; session.Search("test", 50); }
        Assert.Equal("invalid_id", (await session.Run(oldest, default)).Code);
        Assert.Equal("triggered", (await session.Run(newer, default)).Status);
    }

    [Fact]
    public async Task ExecutionFailureIsStructured()
    {
        var item = Item(1, "test");
        var session = new McpSearchSession(() => [item], (_, _) => item,
            (_, _) => throw new InvalidOperationException());
        Assert.Equal("execution_failed", (await session.Run(session.Search("test")[0].ActionId, default)).Code);
    }
}
