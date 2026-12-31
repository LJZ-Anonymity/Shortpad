using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Logging;
using Shortpad.Contracts.Mcp;
using Shortpad.Mcp.Tools;
using System.Text;

namespace Shortpad.Mcp
{
    public sealed record McpServerOptions(
        int Port = 37125,
        bool AllowLanAccess = false,
        string AccessToken = "",
        int RateLimitPerMinute = 60);

    public sealed class McpServerManager : IAsyncDisposable
    {
        private static readonly Lazy<McpServerManager> _instance =
            new(() => new McpServerManager(), LazyThreadSafetyMode.ExecutionAndPublication);

        public static McpServerManager Instance => _instance.Value;

        private readonly SemaphoreSlim _lock = new(1, 1);
        private readonly ConcurrentQueue<DateTime> _requestTimestamps = new();
        private readonly Lock _rateLock = new();

        private IMcpActionService? _actionService;
        private WebApplication? _app;
        public event EventHandler? StatusChanged;
        private readonly bool _isolatedTestHost;
        private McpServerManager(bool isolatedTestHost = false) { _isolatedTestHost = isolatedTestHost; }

        internal static McpServerManager CreateIsolatedTestHost(IMcpActionService service)
        {
            var manager = new McpServerManager(true);
            manager.ConfigureActionService(service);
            return manager;
        }

        internal Uri? BoundTestEndpoint => !_isolatedTestHost ? null :
            _app?.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses
                .Select(address => new Uri(address.TrimEnd('/') + "/mcp")).SingleOrDefault();

        public McpServerStatus Status { get; private set; } = McpServerStatus.Stopped;

        public string? LastError { get; private set; }

        public bool IsRunning => Status == McpServerStatus.Running;

        /// <summary>
        /// 注入或更新动作服务实现（可在启动前或设置变更时调用）
        /// </summary>
        public void ConfigureActionService(IMcpActionService actionService)
        {
            _actionService = actionService ?? throw new ArgumentNullException(nameof(actionService));
        }

        public Task StartAsync(int port = 37125, CancellationToken cancellationToken = default)
            => StartAsync(new McpServerOptions(Port: port), cancellationToken);

        public async Task StartAsync(McpServerOptions options, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(options);
            if ((options.Port is < 1024 or > 65535) && !(_isolatedTestHost && options.Port == 0 && !options.AllowLanAccess))
                throw new ArgumentOutOfRangeException(nameof(options.Port), "端口号必须在 1024 到 65535 之间。");

            // 局域网模式下空令牌等同于完全无鉴权，任何人都能调用动作，因此在服务端硬性拒绝，
            // 不依赖界面提示或用户确认。
            if (RequiresAccessToken(options.AllowLanAccess, options.AccessToken))
                throw new InvalidOperationException(
                    "开启局域网访问前必须设置访问令牌，否则同一网络内的设备可无需认证调用 Shortpad。");

            var actionService = _actionService
                ?? throw new InvalidOperationException("尚未配置 IMcpActionService，请先调用 McpServerManager.Instance.ConfigureActionService(...)。");

            await _lock.WaitAsync(cancellationToken);

            try
            {
                if (IsRunning) return;

                Status = McpServerStatus.Starting;
                LastError = null;
                ClearRateLimitHistory();

                StatusChanged?.Invoke(this, EventArgs.Empty);

                WebApplication? app = null;

                try
                {
                    var host = options.AllowLanAccess ? "0.0.0.0" : "127.0.0.1";
                    var builder = WebApplication.CreateBuilder();
                    if (_isolatedTestHost) builder.Logging.ClearProviders();
                    builder.WebHost.UseUrls($"http://{host}:{options.Port}");

                    builder.Services.AddSingleton<IMcpActionService>(actionService);
                    builder.Services
                        .AddMcpServer(serverOptions =>
                        {
                            serverOptions.ServerInstructions =
                                "没有有效 ID 时，用 shortpad_search 搜索短关键词，如“浏览器”。支持标题子串、英文首字母和多关键词。" +
                                "无结果可换短词或同义名称重试，也可能受权限限制。应用和窗口的搜索、执行权限分别开启，插件仅限回环且需验证指纹。搜索只读；仍有效且匹配目标的原始 actionId 可直接交给 shortpad_run，动作修改、删除、权限变更、ID 过期或服务重启后需重新搜索并确认授权。勿猜 ID 或绕过权限；triggered 仅表示已触发。组合动作返回 executionId，可用 shortpad_status 查询或请求取消。";
                        })
                        .WithHttpTransport(transportOptions =>
                        {
                            transportOptions.SessionMode = HttpServerSessionMode.Stateless;
                        })
                        .WithToolsFromAssembly(typeof(ShortpadSearchTools).Assembly);

                    app = builder.Build();

                    app.Use(async (context, next) =>
                    {
                        if (!context.Request.Path.StartsWithSegments("/mcp", StringComparison.OrdinalIgnoreCase))
                        {
                            await next();
                            return;
                        }

                        if (!McpTransportSecurity.IsTrustedRequest(context.Request, options.AllowLanAccess))
                        {
                            context.Response.StatusCode = StatusCodes.Status403Forbidden;
                            return;
                        }

                        if (!IsAuthorized(context.Request, options.AccessToken))
                        {
                            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                            context.Response.ContentType = "application/json; charset=utf-8";
                            await context.Response.WriteAsync("""{"error":"Unauthorized","message":"无效或缺失 Bearer 访问令牌。"}""");
                            return;
                        }

                        if (!TryAcquireRateLimitSlot(options.RateLimitPerMinute))
                        {
                            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                            context.Response.ContentType = "application/json; charset=utf-8";
                            await context.Response.WriteAsync("""{"error":"Too Many Requests","message":"已达到每分钟最大执行次数限制。"}""");
                            return;
                        }

                        try
                        {
                            using var origin = McpRequestOrigin.Enter(context.Connection.RemoteIpAddress);
                            await next();
                        }
                        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
                        {
                            // 客户端主动取消或断开连接，属于正常中断，无需作为服务端错误抛出
                            if (!context.Response.HasStarted)
                            {
                                context.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
                            }
                        }
                        catch (TaskCanceledException)
                        {
                            // 服务端停止或下游传输取消
                            if (!context.Response.HasStarted)
                            {
                                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                            }
                        }
                    });

                    app.MapMcp("/mcp");
                    await app.StartAsync(cancellationToken);

                    _app = app;
                    Status = McpServerStatus.Running;

                    StatusChanged?.Invoke(this, EventArgs.Empty);
                }
                catch
                {
                    if (app != null)
                        await app.DisposeAsync();

                    throw;
                }
            }
            catch (Exception ex)
            {
                Status = McpServerStatus.Error;
                LastError = ex.ToString();

                StatusChanged?.Invoke(this, EventArgs.Empty);
                throw;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            await _lock.WaitAsync(cancellationToken);

            try
            {
                if (_app == null)
                {
                    if (Status != McpServerStatus.Stopped)
                    {
                        Status = McpServerStatus.Stopped;
                        StatusChanged?.Invoke(this, EventArgs.Empty);
                    }
                    return;
                }

                var app = _app;
                _app = null;

                try
                {
                    await app.StopAsync(cancellationToken);
                }
                finally
                {
                    await app.DisposeAsync();
                    Status = McpServerStatus.Stopped;
                    StatusChanged?.Invoke(this, EventArgs.Empty); // 【新增】
                }
            }
            finally
            {
                _lock.Release();
            }
        }

        /// <summary>
        /// 局域网访问是否缺少必要的访问令牌。回环监听允许无令牌（只有本机可访问）。
        /// </summary>
        public static bool RequiresAccessToken(bool allowLanAccess, string? accessToken)
            => allowLanAccess && string.IsNullOrWhiteSpace(accessToken);

        private static bool IsAuthorized(HttpRequest request, string expectedToken)
        {
            // 空令牌只可能出现在回环模式，此时本机请求无需认证
            if (string.IsNullOrWhiteSpace(expectedToken))
                return true;

            if (!request.Headers.TryGetValue("Authorization", out var authValues))
                return false;

            var header = authValues.ToString();
            const string prefix = "Bearer ";
            if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            var providedToken = header[prefix.Length..].Trim();
            if (string.IsNullOrEmpty(providedToken))
                return false;

            byte[] left = Encoding.UTF8.GetBytes(providedToken);
            byte[] right = Encoding.UTF8.GetBytes(expectedToken.Trim());
            return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
        }

        private bool TryAcquireRateLimitSlot(int rateLimitPerMinute)
        {
            if (rateLimitPerMinute <= 0)
                return true;

            lock (_rateLock)
            {
                var now = DateTime.UtcNow;
                var windowStart = now.AddMinutes(-1);

                while (_requestTimestamps.TryPeek(out var oldest) && oldest < windowStart)
                {
                    _requestTimestamps.TryDequeue(out _);
                }

                if (_requestTimestamps.Count >= rateLimitPerMinute)
                    return false;

                _requestTimestamps.Enqueue(now);
                return true;
            }
        }

        private void ClearRateLimitHistory()
        {
            lock (_rateLock)
            {
                while (_requestTimestamps.TryDequeue(out _)) { }
            }
        }

        public async ValueTask DisposeAsync()
        {
            await StopAsync();
            _lock.Dispose();
        }
    }
}
