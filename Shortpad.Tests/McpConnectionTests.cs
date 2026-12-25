using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Shortpad.Mcp;
using Xunit;

namespace Shortpad.Tests;

public sealed class McpConnectionTests
{
    private sealed class Handler(Func<string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct));
            return respond(json.RootElement.GetProperty("method").GetString()!);
        }
    }

    [Fact]
    public async Task ProbeUsesHandshakeAndListsTools()
    {
        var calls = new List<string>();
        using var client = new HttpClient(new Handler(method =>
        {
            calls.Add(method);
            string body = method switch
            {
                "initialize" => """{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"2025-03-26"}}""",
                "tools/list" => """{"jsonrpc":"2.0","id":2,"result":{"tools":[{},{}]}}""",
                _ => "{}"
            };
            return new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }));
        var result = await McpConnectionProbe.TestAsync(client, new Uri("http://localhost/mcp"), null);
        Assert.Equal("ok", result.Code);
        Assert.Equal(2, result.ToolCount);
        Assert.Equal(new[] { "initialize", "notifications/initialized", "tools/list" }, calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "auth_failed")]
    [InlineData(HttpStatusCode.BadRequest, "protocol_failed")]
    public async Task ProbeRejectsHttpErrors(HttpStatusCode status, string expected)
    {
        using var client = new HttpClient(new Handler(_ => new(status)));
        Assert.Equal(expected, (await McpConnectionProbe.TestAsync(client, new Uri("http://localhost/mcp"), "secret")).Code);
    }

    [Fact]
    public void ConfigMasksSecretsByDefault()
    {
        foreach (string client in new[] { "Cursor", "Claude Code" })
        {
            Assert.DoesNotContain("secret-value", McpClientConfig.Generate(client, 37125, "secret-value"));
            Assert.Contains("secret-value", McpClientConfig.Generate(client, 37125, "secret-value", true));
        }
        Assert.Contains("bearer_token_env_var", McpClientConfig.Generate("Codex", 37125, "secret-value", true));
        Assert.DoesNotContain("secret-value", McpClientConfig.Generate("Codex", 37125, "secret-value", true));
        using var json = JsonDocument.Parse(McpClientConfig.Generate("Cursor", 37125, null));
        Assert.Equal("http://127.0.0.1:37125/mcp",
            json.RootElement.GetProperty("mcpServers").GetProperty("shortpad").GetProperty("url").GetString());
    }
}
