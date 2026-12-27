using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Plugins;

namespace Shortpad.Tests.PluginFixture;

// Metadata-only fixture. This method is never called.
internal static class InertNativeImport
{
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetForegroundWindow")]
    internal static extern nint GetForegroundWindow();
}

// Test-only module. Activation has no external effects.
public sealed class InertPlugin : IPluginModule, IPluginContextMenu
{
    public string Id => "com.shortpad.tests.verified";
    public string Name => "Verified fixture";
    public Version Version => new(1, 0);
    public string Author => "Tests";
    public string Description => "Inert fixture";
    public byte[] IconData => [];
    public bool HasContextMenu => true;
    public int MinHostApiVersion => HostProtocol.Version;
    public Task ActivateAsync(IPluginHostContext context) => Task.CompletedTask;
    public Task DeactivateAsync() => Task.CompletedTask;
    public IReadOnlyList<PluginMenuItem> GetMenuItems() =>
        [new("enabled", "Enabled"), new("disabled", "Disabled", false)];
    public Task InvokeMenuItemAsync(string itemId) => Task.CompletedTask;
}
