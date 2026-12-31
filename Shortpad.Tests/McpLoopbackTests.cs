using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shortpad.Contracts.Mcp;
using Shortpad.Contracts.Models;
using Shortpad.Mcp;
using Shortpad.Managers;
using Shortpad.Services.Mcp;
using Xunit;

namespace Shortpad.Tests;

public sealed class McpLoopbackTests
{
    [Fact]
    public async Task RejectsForeignOriginsAndReboundHostsBeforeAuthentication()
    {
        await using var host = McpServerManager.CreateIsolatedTestHost(new Fake());
        await host.StartAsync(new McpServerOptions(0, false, "test-token", 100));
        var endpoint = host.BoundTestEndpoint!;
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        async Task<HttpStatusCode> Probe(string? origin, string? hostHeader)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
            { Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "ping" }) };
            request.Headers.Authorization = new("Bearer", "test-token");
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.Accept.ParseAdd("text/event-stream");
            if (origin != null) request.Headers.TryAddWithoutValidation("Origin", origin);
            if (hostHeader != null) request.Headers.Host = hostHeader;
            using var response = await client.SendAsync(request);
            return response.StatusCode;
        }
        Assert.Equal(HttpStatusCode.Forbidden, await Probe("https://example.org", null));
        Assert.Equal(HttpStatusCode.Forbidden, await Probe("null", null));
        Assert.Equal(HttpStatusCode.Forbidden, await Probe(null, $"example.org:{endpoint.Port}"));
        Assert.Equal(HttpStatusCode.Forbidden, await Probe($"http://localhost:{endpoint.Port}", null));
        Assert.NotEqual(HttpStatusCode.Forbidden, await Probe(endpoint.GetLeftPart(UriPartial.Authority), null));
        Assert.NotEqual(HttpStatusCode.Forbidden, await Probe(null, null));
    }

    [Fact]
    public async Task ExternalScopeUsesHttpOriginAndRechecksFakeTarget()
    {
        bool allowed = true;
        int calls = 0;
        var target = new McpExternalTarget(McpExternalKind.Window, "private", "pid-start-v1", "Editor");
        McpExternalTarget? current = target;
        var external = new McpExternalSearchSession(() => McpRequestOrigin.IsLoopback, _ => allowed,
            (_, _) => [target], (_, _) => current, (_, _) => allowed,
            (_, _) => { calls++; return Task.FromResult(true); });
        await using var host = McpServerManager.CreateIsolatedTestHost(new McpActionService(external: external));
        await host.StartAsync(new McpServerOptions(0, false, "test-token", 100));
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        var endpoint = host.BoundTestEndpoint!;
        async Task<JsonElement> Call(string name, object args, int id)
        {
            using var doc = await Send(client, endpoint, new { jsonrpc = "2.0", id, method = "tools/call",
                @params = new { name, arguments = args } }, "test-token");
            return doc.RootElement.GetProperty("result").GetProperty("structuredContent").Clone();
        }
        var search = await Call("shortpad_search", new { query = "/win Editor" }, 1);
        string id = search.GetProperty("items")[0].GetProperty("actionId").GetString()!;
        current = target with { Identity = "reused" };
        Assert.Equal("stale", (await Call("shortpad_run", new { actionId = id }, 2)).GetProperty("code").GetString());
        current = target;
        allowed = false;
        Assert.Equal("forbidden", (await Call("shortpad_run", new { actionId = id }, 3)).GetProperty("code").GetString());
        allowed = true;
        Assert.Equal("triggered", (await Call("shortpad_run", new { actionId = id }, 4)).GetProperty("status").GetString());
        Assert.Equal(1, calls);
    }

    private sealed class Fake : IMcpActionService, IMcpSearchSession, IMcpExecutionStatus
    {
        internal long Time;
        internal int Executions;
        internal McpActionSnapshot? Current = new(new(1, "GitHub", "_global", ActionType.OpenWebsite), "v1", true);
        private readonly McpSearchSession session;
        internal Fake()
        {
            session = new(() => Current == null ? [] : [Current], (_, _) => Current,
                (_, ct) => { ct.ThrowIfCancellationRequested(); Executions++; return Task.FromResult(new McpCommandResult("triggered", "ok", "")); },
                () => Time);
        }
        public IReadOnlyList<ActionInfo> SearchByName(string keyword) => [];
        public ActionInfo? GetById(int buttonId, string tableName) => null;
        public Task<ActionRunResult> RunAsync(int buttonId, string tableName) => throw new NotSupportedException();
        public IReadOnlyList<McpSearchItem> Search(string query, int limit = 8) => session.Search(query, limit);
        public Task<McpCommandResult> Run(string actionId, CancellationToken ct) => session.Run(actionId, ct);
        public McpExecutionStatus GetStatus(string executionId) => executionId == "test-execution"
            ? new("completed", "ok", 2) : new("failed", "invalid_execution_id");
        public McpExecutionStatus Cancel(string executionId) => GetStatus(executionId);
    }

    private static async Task<JsonDocument> Send(HttpClient client, Uri endpoint, object payload, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = JsonContent.Create(payload) };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        string body = await response.Content.ReadAsStringAsync();
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            body = body.Split((char)10).Where(x => x.StartsWith("data:", StringComparison.Ordinal))
                .Select(x => x[5..].Trim()).First();
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
    }

    [Fact]
    public async Task RealHttpHandshakeAndToolCalls_UseIsolatedService()
    {
        var fake = new Fake();
        await using var host = McpServerManager.CreateIsolatedTestHost(fake);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        await host.StartAsync(new McpServerOptions(0, false, "test-token", 100), timeout.Token);
        var endpoint = Assert.IsType<Uri>(host.BoundTestEndpoint);
        Assert.Equal("127.0.0.1", endpoint.Host);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        Assert.Equal("auth_failed", (await McpConnectionProbe.TestAsync(client, endpoint, null)).Code);
        Assert.Equal("auth_failed", (await McpConnectionProbe.TestAsync(client, endpoint, "wrong")).Code);
        var probe = await McpConnectionProbe.TestAsync(client, endpoint, "test-token");
        Assert.Equal("ok", probe.Code);
        Assert.Equal(3, probe.ToolCount);
        using var init = await Send(client, endpoint, new { jsonrpc = "2.0", id = 1, method = "initialize",
            @params = new { protocolVersion = "2025-03-26", capabilities = new { }, clientInfo = new { name = "test", version = "1" } } }, "test-token");
        using var initialized = await Send(client, endpoint, new { jsonrpc = "2.0", method = "notifications/initialized" }, "test-token");
        using var list = await Send(client, endpoint, new { jsonrpc = "2.0", id = 2, method = "tools/list" }, "test-token");
        var names = list.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString()).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { "shortpad_run", "shortpad_search", "shortpad_status" }, names);
        async Task<JsonElement> Call(string name, object args, int id)
        {
            using var doc = await Send(client, endpoint, new { jsonrpc = "2.0", id, method = "tools/call",
                @params = new { name, arguments = args } }, "test-token");
            return doc.RootElement.GetProperty("result").GetProperty("structuredContent").Clone();
        }
        var search = await Call("shortpad_search", new { query = "GitHub" }, 3);
        var status = await Call("shortpad_status", new { executionId = "test-execution" }, 9);
        Assert.Equal("completed", status.GetProperty("status").GetString());
        Assert.Equal(2, status.GetProperty("dispatched").GetInt32());
        Assert.Equal("invalid_execution_id", (await Call("shortpad_status", new { executionId = "bad" }, 10)).GetProperty("code").GetString());
        var actionId = search.GetProperty("items")[0].GetProperty("actionId").GetString()!;
        Assert.Equal(0, fake.Executions);
        Assert.Equal("invalid_id", (await Call("shortpad_run", new { actionId = "fake" }, 4)).GetProperty("code").GetString());
        fake.Current = fake.Current! with { Fingerprint = "v2" };
        Assert.Equal("stale", (await Call("shortpad_run", new { actionId }, 5)).GetProperty("code").GetString());
        fake.Current = fake.Current with { Fingerprint = "v1", Allowed = false };
        Assert.Equal("forbidden", (await Call("shortpad_run", new { actionId }, 6)).GetProperty("code").GetString());
        Assert.Equal(0, fake.Executions);
        fake.Current = fake.Current with { Allowed = true };
        Assert.Equal("triggered", (await Call("shortpad_run", new { actionId }, 7)).GetProperty("status").GetString());
        fake.Time = 300_000;
        Assert.Equal("expired", (await Call("shortpad_run", new { actionId }, 8)).GetProperty("code").GetString());
        Assert.Equal(1, fake.Executions);
    }

    [Fact]
    public async Task RateLimitAndLanValidationRemainActive()
    {
        await using var host = McpServerManager.CreateIsolatedTestHost(new Fake());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => host.StartAsync(new McpServerOptions(0, true, "token")));
        await host.StartAsync(new McpServerOptions(0, false, "token", 1));
        using var client = new HttpClient();
        var endpoint = host.BoundTestEndpoint!;
        using var first = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = JsonContent.Create(new { }) };
        first.Headers.Authorization = new("Bearer", "token");
        using var response = await client.SendAsync(first);
        using var second = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = JsonContent.Create(new { }) };
        second.Headers.Authorization = new("Bearer", "token");
        using var limited = await client.SendAsync(second);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }
}


