using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Plugins;

namespace Shortpad.Tests.PluginFixture;

// Test-only module. Activation has no external effects.
public sealed class InertPlugin : IPluginModule
{
    public string Id => "com.shortpad.tests.verified";
    public string Name => "Verified fixture";
    public Version Version => new(1, 0);
    public string Author => "Tests";
    public string Description => "Inert fixture";
    public byte[] IconData => [];
    public bool HasContextMenu => false;
    public int MinHostApiVersion => HostProtocol.Version;
    public Task ActivateAsync(IPluginHostContext context) => Task.CompletedTask;
    public Task DeactivateAsync() => Task.CompletedTask;
}
