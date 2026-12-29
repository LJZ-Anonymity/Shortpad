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
public sealed class FakePlugin : IPluginModule, IPluginActions, IPluginInitialization, IPluginSettings, IPluginActionExecution
{
    private IPluginHostContext? context;
    private int activations;
    private string CountPath => Path.Combine(context!.DataDirectory, "count.txt");
    public PluginSettingsPage GetSettings() =>
        context is null ? throw new InvalidOperationException("Settings initialized incorrectly.") :
        new("Test", [new("count", "Count", PluginSettingKind.Integer,
            File.Exists(CountPath) ? File.ReadAllText(CountPath) : "3", "3", Minimum:1, Maximum:10)]);
    public async Task SaveSettingsAsync(IReadOnlyDictionary<string,string> values)
    {
        string value = values["count"];
        if (value == "8") throw new InvalidDataException("Simulated persistence failure.");
        if (value == "9")
        {
            File.WriteAllText(Path.Combine(context!.DataDirectory, "save-started"), "started");
            string release = Path.Combine(context.DataDirectory, "allow-save-complete");
            var deadline = DateTime.UtcNow.AddSeconds(45);
            while (!File.Exists(release) && DateTime.UtcNow < deadline) await Task.Delay(50);
            if (!File.Exists(release)) throw new TimeoutException("Test did not release the delayed save.");
        }
        string temporary = CountPath + ".tmp";
        File.WriteAllText(temporary, value);
        File.Move(temporary, CountPath, overwrite: true);
        File.AppendAllText(Path.Combine(context!.DataDirectory, "save-log"), value + Environment.NewLine);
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
    public Task ActivateAsync(IPluginHostContext context) { activations++; File.WriteAllText(Path.Combine(context.DataDirectory, "activated"), activations.ToString()); return Task.CompletedTask; }
    public Task DeactivateAsync()
    {
        context = null;
        return Task.CompletedTask;
    }
    public IReadOnlyList<PluginActionDefinition> GetActions() => [
        new("test", "Test"),
        new("typed", "Typed") { Parameter = new(PluginActionParameterKind.Integer, Required: true, Minimum: 1, Maximum: 5) },
        new("result-ok", "Result OK") { ExecutionKind = PluginActionExecutionKind.Result },
        new("result-fail", "Result failure") { ExecutionKind = PluginActionExecutionKind.Result },
        new("cancel", "Cancel") { ExecutionKind = PluginActionExecutionKind.Cancellable },
        new("late", "Late") { ExecutionKind = PluginActionExecutionKind.Cancellable },
        new("result-wait", "Result wait") { ExecutionKind = PluginActionExecutionKind.Result }
    ];

    public async Task<PluginActionOutcome> ExecuteActionAsync(PluginActionInvocation invocation, CancellationToken cancellationToken)
    {
        if (context is null) throw new InvalidOperationException("Missing initialization.");
        switch (invocation.ActionId)
        {
            case "result-ok": return new(PluginActionCompletion.Completed, "result succeeded");
            case "result-fail": return new(PluginActionCompletion.Failed, "result failed");
            case "cancel":
                File.WriteAllText(Path.Combine(context.DataDirectory, "cancel-started"), "started");
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new(PluginActionCompletion.Completed);
            case "late":
            case "result-wait":
                File.AppendAllText(Path.Combine(context.DataDirectory, invocation.ActionId + "-started"), "started" + Environment.NewLine);
                string release = Path.Combine(context.DataDirectory, invocation.ActionId + "-release");
                var deadline = DateTime.UtcNow.AddSeconds(45);
                while (!File.Exists(release) && DateTime.UtcNow < deadline) await Task.Delay(50);
                if (!File.Exists(release)) return new(PluginActionCompletion.Failed, "test did not release");
                if (invocation.ActionId == "result-wait" && cancellationToken.CanBeCanceled)
                    return new(PluginActionCompletion.Failed, "result-only received cancel capability");
                return new(PluginActionCompletion.Completed, "late completed");
            default: return new(PluginActionCompletion.Failed);
        }
    }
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

    [Fact]
    public async Task InteractiveSettingsLeaseBlocksVerifiedAliasAndPreservesLateSave()
    {
        string exe = FindHostExecutable() ?? throw new InvalidOperationException("Missing test host.");
        string root = AppContext.BaseDirectory;
        string alias = typeof(FakePlugin).Assembly.Location;
        string data = TempRoot("interactive-save");
        // Use a disposable copy; the uninstall test cannot affect the executing test assembly.
        string module = Path.Combine(root, "FakePluginAlias-" + Guid.NewGuid().ToString("N") + ".dll");
        File.Copy(alias, module);
        string staged = module + ".tmp";
        File.Copy(alias, staged);
        var loader = new Shortpad.Plugins.ModuleLoader(root, data, Path.Combine(data, "disabled.json"), exe);
        var availability = new Shortpad.Plugins.PluginAvailabilityStore(root, Path.Combine(data, "disabled.json"));
        string id = "com.shortpad.tests.fake";
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(module)));
        string pluginData = loader.GetPluginDataPath(id);
        try
        {
            var session = await Task.Run(() => Shortpad.Plugins.ModuleLoader.PluginSettingsSession.Open(loader, module));
            Assert.False(File.Exists(Path.Combine(pluginData, "activated")));
            Assert.False(await Task.Run(() => loader.TryLoadModule(module)));
            Assert.False(await Task.Run(() => loader.LoadVerifiedModule(module, hash, id, () => true)));
            Assert.False(await Task.Run(() => loader.LoadVerifiedModule(alias, hash, id, () => true)));
            Assert.False(await Task.Run(() => loader.TryLoadModule(alias)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() =>
                Shortpad.Plugins.ModuleLoader.PluginSettingsSession.Open(loader, module)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() =>
                Shortpad.Plugins.ModuleLoader.PluginSettingsSession.Open(loader, alias)));
            await Task.Run(() => session.Save(new Dictionary<string,string> { ["count"] = "4" }));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => session.Save(new Dictionary<string,string> { ["count"] = "8" })));
            Assert.Equal("4", File.ReadAllText(Path.Combine(pluginData, "count.txt")));
            await Assert.ThrowsAsync<TimeoutException>(() => Task.Run(() => session.Save(new Dictionary<string,string> { ["count"] = "9" })));
            Assert.True(File.Exists(Path.Combine(pluginData, "save-started")));
            Assert.Equal("4", File.ReadAllText(Path.Combine(pluginData, "count.txt")));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => session.Save(new Dictionary<string,string> { ["count"] = "5" })));
            session.Dispose();
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => loader.SetPluginEnabled(module, false)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => loader.UninstallPluginFile(module)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => loader.ReplacePluginFile(module, staged, true)));
            Assert.True(File.Exists(staged));
            Assert.True(availability.IsEnabled(module));
            Assert.True(File.Exists(module));
            Assert.Equal("4", File.ReadAllText(Path.Combine(pluginData, "count.txt")));
            Assert.False(await Task.Run(() => loader.TryLoadModule(module)));
            Assert.False(await Task.Run(() => loader.LoadVerifiedModule(module, hash, id, () => true)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() =>
                Shortpad.Plugins.ModuleLoader.PluginSettingsSession.Open(loader, module)));

            File.WriteAllText(Path.Combine(pluginData, "allow-save-complete"), "released");
            // The lease remains reserved until the late response and temporary host exit.
            var deadline = DateTime.UtcNow.AddSeconds(15);
            Shortpad.Plugins.ModuleLoader.PluginSettingsSession? reopened = null;
            while (DateTime.UtcNow < deadline)
            {
                try { reopened = await Task.Run(() => Shortpad.Plugins.ModuleLoader.PluginSettingsSession.Open(loader, module)); break; }
                catch (InvalidOperationException) { await Task.Delay(250); }
            }
            Assert.NotNull(reopened);
            Assert.Equal("9", Assert.Single(reopened!.Page.Fields).Value);
            Assert.Equal(["4", "9"], File.ReadAllLines(Path.Combine(pluginData, "save-log")));
            reopened.Dispose();

            // Ordinary host can start after release; reopening settings reuses that handle.
            deadline = DateTime.UtcNow.AddSeconds(10);
            bool started = false;
            while (DateTime.UtcNow < deadline)
            {
                if (await Task.Run(() => loader.TryLoadModule(module))) { started = true; break; }
                await Task.Delay(250);
            }
            Assert.True(started);
            Assert.Single(loader.GetAllCachedMetadata());
            using var borrowed = await Task.Run(() => Shortpad.Plugins.ModuleLoader.PluginSettingsSession.Open(loader, module));
            Assert.Equal("9", Assert.Single(borrowed.Page.Fields).Value);
            Assert.Equal("1", File.ReadAllText(Path.Combine(pluginData, "activated")));
            Assert.False(await Task.Run(() => loader.TryLoadModule(module)));
            await Task.Run(() => borrowed.Save(new Dictionary<string,string> { ["count"] = "5" }));
            Assert.Equal("5", File.ReadAllText(Path.Combine(pluginData, "count.txt")));
            Assert.Single(loader.GetAllCachedMetadata());
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => loader.SetPluginEnabled(module, false)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => loader.UninstallPluginFile(module)));
            Assert.True(availability.IsEnabled(module));
            Assert.True(File.Exists(module));
            Assert.Equal("5", File.ReadAllText(Path.Combine(pluginData, "count.txt")));
            borrowed.Dispose();

            deadline = DateTime.UtcNow.AddSeconds(10);
            bool disabled = false;
            while (DateTime.UtcNow < deadline)
            {
                try { await Task.Run(() => loader.SetPluginEnabled(module, false)); disabled = true; break; }
                catch (InvalidOperationException) { await Task.Delay(250); }
            }
            Assert.True(disabled);
            Assert.False(availability.IsEnabled(module));
            Assert.Empty(loader.GetAllCachedMetadata());
            Assert.True(File.Exists(module));
            await Task.Run(() => loader.SetPluginEnabled(module, true));
            Assert.True(availability.IsEnabled(module));
            await Task.Run(() => loader.UninstallPluginFile(module));
            Assert.False(File.Exists(module));
            Assert.False(availability.IsEnabled(module));
            Assert.Equal("5", File.ReadAllText(Path.Combine(pluginData, "count.txt")));
        }
        finally
        {
            await Task.Run(loader.UnloadAll);
            File.Delete(module);
            File.Delete(staged);
        }
    }

    [Fact]
    public async Task VerifiedHostCannotBeDowngradedForSettingsOrMenu()
    {
        string exe = FindHostExecutable() ?? throw new InvalidOperationException("Missing test host.");
        string root = AppContext.BaseDirectory;
        string data = TempRoot("verified-settings");
        string module = typeof(Shortpad.Tests.PluginFixture.InertPlugin).Assembly.Location;
        string id = "com.shortpad.tests.verified";
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(module)));
        var loader = new Shortpad.Plugins.ModuleLoader(root, data, Path.Combine(data, "disabled.json"), exe);
        try
        {
            Assert.True(await Task.Run(() => loader.LoadVerifiedModule(module, hash, id, () => true)));
            Assert.Single(loader.GetAllCachedMetadata());
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() =>
                Shortpad.Plugins.ModuleLoader.PluginSettingsSession.Open(loader, module)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() =>
                Shortpad.Plugins.ModuleLoader.PluginMenuSession.Open(loader, module)));
            Assert.Single(loader.GetAllCachedMetadata());
        }
        finally { await Task.Run(loader.UnloadAll); }
    }

    private static async Task WaitForMarkerAsync(string folder, string marker)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!File.Exists(Path.Combine(folder, marker)) && DateTime.UtcNow < deadline) await Task.Delay(50);
        Assert.True(File.Exists(Path.Combine(folder, marker)), "Missing marker: " + marker);
    }

    [Fact]
    public async Task CancelControlUsesUniqueRequestIdAndDoesNotDispatchOtherBusinessCommands()
    {
        string exe = FindHostExecutable() ?? throw new InvalidOperationException("Missing test host.");
        string root = AppContext.BaseDirectory, data = TempRoot("cancel-control");
        string module = typeof(FakePlugin).Assembly.Location;
        string pluginData = HostProtocol.GetPluginDataDirectory(data, "com.shortpad.tests.fake");
        string pipe = "Shortpad-plugin-test-" + Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        foreach (string arg in new[] { module, pipe, root, data }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
            await client.ConnectAsync(10000);
            using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
            using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            async Task Send(string id, string type, object? payload = null) => await writer.WriteLineAsync(JsonSerializer.Serialize(
                new HostEnvelope(id, MessageKind.Request, type, payload is null ? null : JsonSerializer.SerializeToElement(payload))));
            async Task<(string Id, HostResult Result)> Read()
            {
                string line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)) ?? throw new IOException("closed");
                var envelope = JsonSerializer.Deserialize<HostEnvelope>(line)!;
                return (envelope.RequestId, envelope.Payload!.Value.Deserialize<HostResult>()!);
            }
            await Send("handshake", "handshake", new HandshakeRequest(HostProtocol.Version));
            Assert.True((await Read()).Result.Ok);
            await Send("action", "plugin-action", new PluginActionInvocation("cancel", null, null));
            await WaitForMarkerAsync(pluginData, "cancel-started");
            await Send("wrong", "cancel-operation", "different");
            Assert.Equal(HostProtocol.ErrorCancelUnavailable, (await Read()).Result.ErrorCode);
            await Send("settings-busy", "settings-save", new Dictionary<string,string> { ["count"] = "5" });
            var busy = await Read();
            Assert.Equal("settings-busy", busy.Id);
            Assert.Equal(HostProtocol.ErrorBusy, busy.Result.ErrorCode);
            Assert.False(File.Exists(Path.Combine(pluginData, "count.txt")));
            await Send("cancel-ack", "cancel-operation", "action");
            var first = await Read();
            var second = await Read();
            var responses = new[] { first, second }.ToDictionary(x => x.Id, x => x.Result);
            Assert.True(responses["cancel-ack"].Ok);
            Assert.False(responses["action"].Ok);
            Assert.Equal(PluginActionCompletion.Cancelled, responses["action"].ActionOutcome?.Completion);
            await Send("stale", "cancel-operation", "action");
            Assert.Equal(HostProtocol.ErrorCancelUnavailable, (await Read()).Result.ErrorCode);

            await Send("result-only", "plugin-action", new PluginActionInvocation("result-wait", null, null));
            await WaitForMarkerAsync(pluginData, "result-wait-started");
            await Send("not-cancellable", "cancel-operation", "result-only");
            Assert.Equal(HostProtocol.ErrorCancelUnavailable, (await Read()).Result.ErrorCode);
            File.WriteAllText(Path.Combine(pluginData, "result-wait-release"), "released");
            Assert.Equal(PluginActionCompletion.Completed, (await Read()).Result.ActionOutcome?.Completion);
            await Send("shutdown", "shutdown");
            Assert.True((await Read()).Result.Ok);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }

    [Fact]
    public async Task ModuleLoaderPropagatesConfirmedCancelAndPreservesLateCompletion()
    {
        string exe = FindHostExecutable() ?? throw new InvalidOperationException("Missing test host.");
        string root = AppContext.BaseDirectory, data = TempRoot("cancel-loader");
        string module = typeof(FakePlugin).Assembly.Location;
        var loader = new Shortpad.Plugins.ModuleLoader(root, data, Path.Combine(data, "disabled.json"), exe);
        string pluginData = loader.GetPluginDataPath("com.shortpad.tests.fake");
        try
        {
            // Legacy and structured result actions still use the same named-action endpoint.
            Assert.True(await Task.Run(() => loader.TryLoadModule(module, new("test", null, null))));
            Assert.True(await Task.Run(() => loader.TryLoadModule(module, new("result-ok", null, null))));
            Assert.False(await Task.Run(() => loader.TryLoadModule(module, new("result-fail", null, null))));
            using var cancel = new CancellationTokenSource();
            PluginActionDefinition? started = null;
            var action = Task.Run(() => loader.TryLoadModule(module, new("cancel", null, null), cancel.Token, d => started = d));
            await WaitForMarkerAsync(pluginData, "cancel-started");
            Assert.Equal(PluginActionExecutionKind.Cancellable, started?.ExecutionKind);
            cancel.Cancel();
            await Assert.ThrowsAsync<OperationCanceledException>(async () => { await action; });
            Assert.Single(loader.GetAllCachedMetadata());

            using var ignored = new CancellationTokenSource();
            var late = Task.Run(() => loader.TryLoadModule(module, new("late", null, null), ignored.Token));
            await WaitForMarkerAsync(pluginData, "late-started");
            ignored.Cancel();
            Assert.False(await late); // timeout unknown, not a confirmed cancellation
            Assert.Single(loader.GetAllCachedMetadata());
            Assert.False(await Task.Run(() => loader.TryLoadModule(module, new("late", null, null))));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => loader.SetPluginEnabled(module, false)));
            File.WriteAllText(Path.Combine(pluginData, "late-release"), "released");
            var deadline = DateTime.UtcNow.AddSeconds(15);
            bool completed = false;
            while (DateTime.UtcNow < deadline)
            {
                if (await Task.Run(() => loader.TryLoadModule(module, new("result-ok", null, null)))) { completed = true; break; }
                await Task.Delay(250);
            }
            Assert.True(completed);
            Assert.Single(File.ReadAllLines(Path.Combine(pluginData, "late-started")));
        }
        finally { await Task.Run(loader.UnloadAll); }
    }

    [Fact]
    public void NamedPluginActionsRemainOutsideMcpVerifiedDefaultActivation()
    {
        Assert.Null(Shortpad.Services.Mcp.McpPluginVerification.Describe(new ButtonData
        {
            ActionType = ActionType.LoadPlugin, Location = typeof(FakePlugin).Assembly.Location,
            Data1 = "cancel"
        }));
    }
}
