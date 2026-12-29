using System.Diagnostics;
using System.IO;
using Xunit;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Plugins;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Shortpad.Tests;

// 协议测试只加载此模块，它不产生任何外部副作用。
public sealed class FakePlugin : IPluginModule, IPluginActions, IPluginInitialization, IPluginSettings
{
    private IPluginHostContext? context;
    private string count = "3";
    private int activations;
    public PluginSettingsPage GetSettings() =>
        context is null || activations != 0 ? throw new InvalidOperationException("Settings initialized incorrectly.") :
        new("Test", [new("count", "Count", PluginSettingKind.Integer, count, "3", Minimum:1, Maximum:10)]);
    public Task SaveSettingsAsync(IReadOnlyDictionary<string,string> values)
    {
        count = values["count"];
        return Task.CompletedTask;
    }
    public string Id => "com.shortpad.tests.fake";
    public string Name => "Fake";
    public Version Version => new(1, 0);
    public string Author => "Tests";
    public string Description => "Inert test module";
    public byte[] IconData => [];
    public bool HasContextMenu => false;
    public int MinHostApiVersion => HostProtocol.Version;
    public Task InitializeAsync(IPluginHostContext host)
    {
        context = host;
        return Task.CompletedTask;
    }
    public Task ActivateAsync(IPluginHostContext context) { activations++; return Task.CompletedTask; }
    public Task DeactivateAsync()
    {
        context = null;
        return Task.CompletedTask;
    }
    public IReadOnlyList<PluginActionDefinition> GetActions() => [new("test", "Test"), new("typed", "Typed") { Parameter = new(PluginActionParameterKind.Integer, Required: true, Minimum: 1, Maximum: 5) }];
    public Task<bool> InvokeActionAsync(PluginActionInvocation invocation) =>
        Task.FromResult(context is not null && (invocation.ActionId == "test" || invocation.ActionId == "typed"));
}

/// <summary>
/// 扩展宿主进程的启动参数与退出码回归。
/// 只验证不依赖管道连接的失败路径：参数错误、模块缺失、配置非法。
/// </summary>
[Trait("Category", "Host")]
public class PluginHostProcessTests
{
    private static string? FindHostExecutable()
    {
        string bundled = Path.Combine(AppContext.BaseDirectory, HostProtocol.HostExecutableName);
        if (File.Exists(bundled)) return bundled;

        // 从测试输出目录向上找到仓库根，再定位 Release/Debug 下的宿主
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 6 && dir is not null; i++)
        {
            foreach (string config in new[] { "Release", "Debug" })
            {
                string candidate = Path.Combine(dir, "Shortpad.PluginHost", "bin", config,
                    "net10.0-windows10.0.17763.0", HostProtocol.HostExecutableName);
                if (File.Exists(candidate)) return candidate;
            }
            dir = Directory.GetParent(dir)?.FullName;
        }

        return null;
    }

    private static (int ExitCode, string Output) Run(params string[] args)
    {
        string exe = FindHostExecutable()
            ?? throw new InvalidOperationException("未找到 Shortpad.PluginHost.exe，请先构建解决方案。");

        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string arg in args) psi.ArgumentList.Add(arg);

        using var process = Process.Start(psi)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        if (!process.WaitForExit(30_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("PluginHost 未在 30 秒内退出。");
        }

        return (process.ExitCode, output);
    }

    private static string TempRoot(string name)
    {
        string path = Path.Combine(Path.GetTempPath(), "shortpad-host-tests", name, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void MissingArguments_ExitWithUsageError()
    {
        var (exitCode, _) = Run();

        Assert.Equal(1, exitCode); // 参数不足
    }

    [Fact]
    public void RelativeExtensionRoot_IsRejected()
    {
        string root = TempRoot("relative");

        var (exitCode, _) = Run(
            Path.Combine(root, "Any.dll"), "pipe", "relative-path", Path.Combine(root, "data"));

        Assert.Equal(1, exitCode); // 扩展根目录必须是绝对路径
    }

    [Fact]
    public void MissingModule_ExitWithLoadFailure()
    {
        string root = TempRoot("missing");

        var (exitCode, _) = Run(
            Path.Combine(root, "NoSuchExtension.dll"), "pipe", root, Path.Combine(root, "data"));

        Assert.Equal(2, exitCode); // 模块加载失败
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FakePlugin_HandshakesAndRespondsToLifecycleCommands(bool verified)
    {
        string exe = FindHostExecutable() ?? throw new InvalidOperationException("PluginHost 未构建。");
        string root = AppContext.BaseDirectory;
        string data = TempRoot("fake");
        string pipe = "Shortpad-plugin-test-" + Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        string module = verified ? typeof(Shortpad.Tests.PluginFixture.InertPlugin).Assembly.Location : typeof(FakePlugin).Assembly.Location;
        foreach (string arg in new[] { module, pipe, root, data })
            start.ArgumentList.Add(arg);
        if (verified)
        {
            start.ArgumentList.Add("--verified-sha256");
            start.ArgumentList.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(module))));
            start.ArgumentList.Add("com.shortpad.tests.verified");
        }
        using var process = Process.Start(start)!;
        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(10000);
            using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
            using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            async Task<HostResult> Send(string type, object? payload = null)
            {
                string id = Guid.NewGuid().ToString("N");
                var request = new HostEnvelope(id, MessageKind.Request, type,
                    payload == null ? null : JsonSerializer.SerializeToElement(payload));
                await writer.WriteLineAsync(JsonSerializer.Serialize(request));
                string line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10))
                    ?? throw new IOException("宿主提前关闭连接。");
                var response = JsonSerializer.Deserialize<HostEnvelope>(line)!;
                Assert.Equal(id, response.RequestId);
                return response.Payload!.Value.Deserialize<HostResult>()!;
            }
            Assert.True((await Send("handshake", new HandshakeRequest(HostProtocol.Version))).Ok);
            Assert.Equal(HostProtocol.ErrorVersionMismatch, (await Send("handshake", new HandshakeRequest(4))).ErrorCode);
            Assert.Equal(verified ? "com.shortpad.tests.verified" : "com.shortpad.tests.fake", (await Send("metadata")).Metadata?.Id);
            if (verified)
            {
                Assert.False((await Send("metadata")).Metadata!.HasSettings);
                Assert.False((await Send("settings-get")).Ok);
                var items = await Send("menu-items");
                Assert.True(items.Ok);
                Assert.Equal(2, items.MenuItems!.Count);
                Assert.True((await Send("menu-invoke", "enabled")).Ok);
                Assert.Equal(HostProtocol.ErrorInvalidMenu, (await Send("menu-invoke", "disabled")).ErrorCode);
                Assert.Equal(HostProtocol.ErrorInvalidMenu, (await Send("menu-invoke", "missing")).ErrorCode);
            }
            else
            {
                Assert.True((await Send("metadata")).Metadata!.HasSettings);
                var settings = await Send("settings-get");
                Assert.True(settings.Ok);
                Assert.Equal("3", Assert.Single(settings.Settings!.Fields).Value);
                Assert.False((await Send("settings-save", new Dictionary<string,string> { ["count"] = "11" })).Ok);
                Assert.Equal("3", Assert.Single((await Send("settings-get")).Settings!.Fields).Value);
                Assert.True((await Send("settings-save", new Dictionary<string,string> { ["count"] = "5" })).Ok);
                Assert.Equal("5", Assert.Single((await Send("settings-get")).Settings!.Fields).Value);
                Assert.Equal(HostProtocol.ErrorMenuUnsupported, (await Send("menu-items")).ErrorCode);
                var definitions = (await Send("metadata")).Metadata!.Actions!;
                Assert.Equal("test", definitions.Single(a => a.Id == "test").Id);
                Assert.Equal(PluginActionParameterKind.Integer, definitions.Single(a => a.Id == "typed").Parameter!.Kind);
                Assert.False((await Send("plugin-action", new PluginActionInvocation("typed", null, null))).Ok);
                Assert.False((await Send("plugin-action", new PluginActionInvocation("typed", "6", null))).Ok);
                Assert.True((await Send("plugin-action", new PluginActionInvocation("typed", "4", null))).Ok);
                Assert.True((await Send("plugin-action", new PluginActionInvocation("test", null, null))).Ok);
                Assert.False((await Send("plugin-action", new PluginActionInvocation("unknown", null, null))).Ok);
            }
            Assert.True((await Send("activate")).Ok);
            Assert.True((await Send("deactivate")).Ok);
            Assert.True((await Send("shutdown")).Ok);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(0, process.ExitCode);
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public void VerifiedHostRejectsChangedImageAndWrongIdentity()
    {
        string module = typeof(Shortpad.Tests.PluginFixture.InertPlugin).Assembly.Location;
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(module)));
        string root = Path.GetDirectoryName(module)!;
        string data = TempRoot("verified-deny");
        Assert.Equal(2, Run(module, "unused", root, data, "--verified-sha256", new string('0', 64), "com.shortpad.tests.verified").ExitCode);
        Assert.Equal(2, Run(module, "unused", root, data, "--verified-sha256", hash, "com.shortpad.tests.wrong").ExitCode);
    }
}
