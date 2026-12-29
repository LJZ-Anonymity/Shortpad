using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Plugins;

namespace Shortpad.Tests.PluginFixture;

// 仅用于元数据测试的夹具，此方法永远不会被调用。
internal static class InertNativeImport
{
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    internal static extern nint GetForegroundWindow();
}

// 仅测试使用的模块，启用后不产生任何外部影响。
public sealed class InertPlugin : IPluginModule, IPluginContextMenu, IPluginInitialization
{
    private IPluginHostContext? context;
    public string Id => "com.shortpad.tests.verified";
    public string Name => "Verified fixture";
    public Version Version => new(1, 0);
    public string Author => "Tests";
    public string Description => "Inert fixture";
    public byte[] IconData => [];
    public bool HasContextMenu => true;
    public int MinHostApiVersion => HostProtocol.Version;
    public Task InitializeAsync(IPluginHostContext host)
    {
        context = host;
        return Task.CompletedTask;
    }
    public Task ActivateAsync(IPluginHostContext context) => Task.CompletedTask;
    public Task DeactivateAsync()
    {
        context = null;
        return Task.CompletedTask;
    }
    public IReadOnlyList<PluginMenuItem> GetMenuItems() =>
        context is null ? throw new InvalidOperationException("缺少宿主上下文。") :
        [new("enabled", "Enabled"), new("disabled", "Disabled", false)];
    public Task InvokeMenuItemAsync(string itemId) =>
        context is null ? throw new InvalidOperationException("缺少宿主上下文。") : Task.CompletedTask;
}
