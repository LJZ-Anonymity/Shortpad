using System.Text.Json;
using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using Shortpad.Contracts.Plugins;
using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public class PluginCommandDispatcherTests
{
    private sealed class Context : IPluginHostContext
    {
        public string PluginId => "test";
        public string DataDirectory => "";
        public int HostApiVersion => HostProtocol.Version;
        public void ShowToast(string message, ToastType type) { }
    }

    private sealed class Module : IPluginModule, IPluginInitialization, IPluginSettings, IPluginContextMenu, IPluginActions
    {
        public string Id => "test";
        public string Name => "测试";
        public Version Version => new(1, 0);
        public string Author => "";
        public string Description => "";
        public byte[] IconData => [];
        public bool HasContextMenu => true;
        public int MinHostApiVersion => 1;
        public int Initialized, Activated, Stopped, Invoked, Saved;
        public Task InitializeAsync(IPluginHostContext context) { Initialized++; return Task.CompletedTask; }
        public Task ActivateAsync(IPluginHostContext context) { Activated++; return Task.CompletedTask; }
        public Task DeactivateAsync() { Stopped++; return Task.CompletedTask; }
        public PluginSettingsPage GetSettings() => new("设置", [new("flag", "开关", PluginSettingKind.Boolean, "true", "true")]);
        public Task SaveSettingsAsync(IReadOnlyDictionary<string, string> values) { Saved++; return Task.CompletedTask; }
        public IReadOnlyList<PluginMenuItem> GetMenuItems() => [new("enabled", "菜单"), new("disabled", "禁用", false)];
        public Task InvokeMenuItemAsync(string itemId) { Invoked++; return Task.CompletedTask; }
        public IReadOnlyList<PluginActionDefinition> GetActions() => [new("action", "动作")];
        public Task<bool> InvokeActionAsync(PluginActionInvocation invocation) { Invoked++; return Task.FromResult(true); }
    }

    private static (Module Module, PluginCommandDispatcher Dispatcher) Create()
    {
        var module = new Module();
        var context = new Context();
        return (module, new PluginCommandDispatcher(module, context, new PluginLifecycle(module, context)));
    }

    private static HostEnvelope Request(string type, object? payload = null) =>
        new("id", MessageKind.Request, type, payload is null ? null : JsonSerializer.SerializeToElement(payload));

    [Fact]
    public async Task HandshakeAndMetadataDoNotActivateOrInitialize()
    {
        var (module, dispatcher) = Create();
        Assert.True((await dispatcher.ExecuteAsync(Request("handshake", new HandshakeRequest(HostProtocol.Version)))).Ok);
        Assert.Equal(HostProtocol.ErrorVersionMismatch,
            (await dispatcher.ExecuteAsync(Request("handshake", new HandshakeRequest(-1)))).ErrorCode);
        Assert.Equal(HostProtocol.ErrorInvalidEnvelope, (await dispatcher.ExecuteAsync(Request("handshake"))).ErrorCode);
        var metadata = await dispatcher.ExecuteAsync(Request("metadata"));
        Assert.Equal("test", metadata.Metadata!.Id);
        Assert.Single(metadata.Metadata.Actions!);
        Assert.Equal(0, module.Initialized);
        Assert.Equal(0, module.Activated);
    }

    [Fact]
    public async Task SettingsAndMenusValidateBeforeChangingPlugin()
    {
        var (module, dispatcher) = Create();
        Assert.True((await dispatcher.ExecuteAsync(Request("settings-get"))).Ok);
        Assert.False((await dispatcher.ExecuteAsync(Request("settings-save", new { flag = "bad" }))).Ok);
        Assert.Equal(0, module.Saved);
        Assert.True((await dispatcher.ExecuteAsync(Request("settings-save", new { flag = "false" }))).Ok);
        Assert.Equal(1, module.Saved);
        Assert.False((await dispatcher.ExecuteAsync(Request("menu-invoke", "disabled"))).Ok);
        Assert.True((await dispatcher.ExecuteAsync(Request("menu-invoke", "enabled"))).Ok);
        Assert.Equal(1, module.Invoked);
        Assert.Equal(1, module.Initialized);
        Assert.Equal(0, module.Activated);
    }

    [Fact]
    public async Task NamedActionAndShutdownPreserveLifecycle()
    {
        var (module, dispatcher) = Create();
        var result = await dispatcher.ExecuteAsync(Request("plugin-action", new PluginActionInvocation("action", null, null)));
        Assert.True(result.Ok);
        Assert.Equal(PluginActionCompletion.Completed, result.ActionOutcome!.Completion);
        Assert.Equal(1, module.Invoked);
        Assert.True((await dispatcher.ExecuteAsync(Request("activate"))).Ok);
        Assert.Equal(1, module.Activated);
        Assert.True((await dispatcher.ExecuteAsync(Request("shutdown"))).Ok);
        Assert.Equal(1, module.Stopped);
        Assert.Equal(HostProtocol.ErrorUnknownCommand, (await dispatcher.ExecuteAsync(Request("unknown"))).ErrorCode);
    }
}
