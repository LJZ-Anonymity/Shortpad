using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Shortpad.Contracts.Launching;
using Shortpad.Mcp.Tools;

namespace Shortpad.Mcp
{
    public enum McpServerStatus
    {
        Stopped,
        Starting,
        Running,
        Error
    }

    public sealed class McpServerManager(IActionLauncher launcher) : IAsyncDisposable
    {
        private readonly SemaphoreSlim _lock = new(1, 1);
        private readonly IActionLauncher _launcher = launcher
                ?? throw new ArgumentNullException(nameof(launcher));
        private WebApplication? _app;

        public McpServerStatus Status { get; private set; }
            = McpServerStatus.Stopped;

        public string? LastError { get; private set; }

        public bool IsRunning => Status == McpServerStatus.Running;

        public async Task StartAsync(
            int port = 37125,
            CancellationToken cancellationToken = default)
        {
            await _lock.WaitAsync(cancellationToken);

            try
            {
                if (IsRunning) return;

                Status = McpServerStatus.Starting;
                LastError = null;

                WebApplication? app = null;

                try
                {
                    var builder = WebApplication.CreateBuilder();

                    builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

                    // 注入 Shortpad 原有的启动器
                    builder.Services.AddSingleton<IActionLauncher>(_launcher);

                    builder.Services
                        .AddMcpServer()
                        .WithHttpTransport(options =>
                        {
                            options.SessionMode =
                                HttpServerSessionMode.Stateless;
                        })
                        .WithToolsFromAssembly(
                            typeof(ShortpadTools).Assembly);

                    app = builder.Build();

                    app.MapMcp("/mcp");

                    await app.StartAsync(cancellationToken);

                    _app = app;
                    Status = McpServerStatus.Running;

                    Console.WriteLine(
                        $"Shortpad MCP started: http://127.0.0.1:{port}/mcp");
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

                Console.WriteLine(
                    $"Shortpad MCP start failed: {LastError}");

                throw;
            }
            finally
            {
                _lock.Release();
            }
        }

        public async Task StopAsync(
            CancellationToken cancellationToken = default)
        {
            await _lock.WaitAsync(cancellationToken);

            try
            {
                if (_app == null)
                {
                    Status = McpServerStatus.Stopped;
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

                    Console.WriteLine("Shortpad MCP stopped.");
                }
            }
            finally
            {
                _lock.Release();
            }
        }

        public async ValueTask DisposeAsync()
        {
            await StopAsync();
            _lock.Dispose();
        }
    }
}