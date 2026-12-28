using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Shortpad.Mcp;

public sealed record McpProbeResult(string Code, string Message, int ToolCount = 0);

/// <summary>
/// 使用最小 MCP 握手流程探测服务是否可达、令牌是否有效以及工具列表是否正常。
/// 支持 JSON 与 SSE 两种响应格式，并返回稳定的错误码供设置界面展示。
/// </summary>
public static class McpConnectionProbe
{
    public static async Task<McpProbeResult> TestAsync(HttpClient client, Uri endpoint, string? token,
        CancellationToken cancellationToken = default)
    {
        // 连接测试最多等待 5 秒，取消令牌由调用方与超时共同控制。
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var ct = timeout.Token;
        try
        {
            string? protocolVersion = null;
            async Task<JsonDocument> Send(object payload, bool notification = false)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = JsonContent.Create(payload)
                };
                request.Headers.Accept.ParseAdd("application/json");
                request.Headers.Accept.ParseAdd("text/event-stream");
                if (protocolVersion is not null)
                    request.Headers.TryAddWithoutValidation("MCP-Protocol-Version", protocolVersion);
                if (!string.IsNullOrWhiteSpace(token))
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
                using var response = await client.SendAsync(request, ct);
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    throw new UnauthorizedAccessException();
                response.EnsureSuccessStatusCode();
                if (notification) return JsonDocument.Parse("{}");
                string body = await response.Content.ReadAsStringAsync(ct);
                if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
                {
                    // SSE 由多行 data 事件组成，只取包含响应 id 的第一条结果。
                    var data = body.Split('\n').Where(l => l.StartsWith("data:", StringComparison.Ordinal))
                        .Select(l => l[5..].Trim()).FirstOrDefault(l => l.Contains("\"id\"", StringComparison.Ordinal));
                    body = data ?? throw new JsonException();
                }
                var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("error", out _) || !doc.RootElement.TryGetProperty("result", out _))
                {
                    doc.Dispose();
                    throw new JsonException();
                }
                return doc;
            }
            // 协商协议版本后，后续请求都要在 MCP-Protocol-Version 头中回传该版本。
            using var init = await Send(new { jsonrpc = "2.0", id = 1, method = "initialize",
                @params = new { protocolVersion = "2025-03-26", capabilities = new { },
                    clientInfo = new { name = "Shortpad connection test", version = "1.0" } } });
            if (!init.RootElement.GetProperty("result").TryGetProperty("protocolVersion", out _))
                throw new JsonException();
            protocolVersion = init.RootElement.GetProperty("result").GetProperty("protocolVersion").GetString()
                ?? throw new JsonException();
            using var initialized = await Send(new { jsonrpc = "2.0", method = "notifications/initialized" }, true);
            using var list = await Send(new { jsonrpc = "2.0", id = 2, method = "tools/list", @params = new { } });
            var tools = list.RootElement.GetProperty("result").GetProperty("tools");
            if (tools.ValueKind != JsonValueKind.Array) throw new JsonException();
            int count = tools.GetArrayLength();
            return new("ok", $"MCP 连接成功，发现 {count} 个工具。", count);
        }
        catch (UnauthorizedAccessException) { return new("auth_failed", "访问令牌验证失败。"); }
        catch (OperationCanceledException) { return new(cancellationToken.IsCancellationRequested ? "cancelled" : "timeout", "连接测试已取消或超时。"); }
        catch (HttpRequestException ex) when (ex.StatusCode is null) { return new("connection_failed", "无法连接 MCP 服务。"); }
        catch (Exception) { return new("protocol_failed", "MCP 协议响应异常。"); }
    }
}
