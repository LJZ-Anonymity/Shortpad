using Shortpad.Contracts.Models;
using Shortpad.Contracts.Plugins;
using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public class PluginLifecycleTests
{
    private sealed class Context : IPluginHostContext
    {
        public string PluginId => "test";
        public string DataDirectory => "";
        public int HostApiVersion => 1;
        public void ShowToast(string message, ToastType type) { }
    }

    private class Module : IPluginModule
    {
        public string Id => "test";
        public string Name => "测试";
        public Version Version => new(1, 0);
        public string Author => "";
        public string Description => "";
        public byte[] IconData => [];
        public bool HasContextMenu => false;
        public int MinHostApiVersion => 1;
        public int Activations, Stops;
        public Task ActivateAsync(IPluginHostContext context) { Activations++; return Task.CompletedTask; }
        public Task DeactivateAsync() { Stops++; return Task.CompletedTask; }
    }

    private sealed class Initializable : Module, IPluginInitialization
    {
        public int Initializations;
        public bool Fail;
        public Task InitializeAsync(IPluginHostContext context)
        {
            Initializations++;
            return Fail ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
        }
    }

    [Fact]
    public async Task InitializeDoesNotActivateAndStopAllowsReinitialization()
    {
        var module = new Initializable();
        var lifecycle = new PluginLifecycle(module, new Context());
        await lifecycle.EnsureInitializedAsync();
        await lifecycle.EnsureInitializedAsync();
        Assert.Equal(1, module.Initializations);
        Assert.Equal(0, module.Activations);
        await lifecycle.StopAsync();
        await lifecycle.StopAsync();
        Assert.Equal(1, module.Stops);
        await lifecycle.EnsureInitializedAsync();
        Assert.Equal(2, module.Initializations);
    }

    [Fact]
    public async Task FailedInitializationCleansUpAndCanRetry()
    {
        var module = new Initializable { Fail = true };
        var lifecycle = new PluginLifecycle(module, new Context());
        await Assert.ThrowsAsync<InvalidOperationException>(lifecycle.EnsureInitializedAsync);
        Assert.Equal(1, module.Stops);
        module.Fail = false;
        await lifecycle.EnsureInitializedAsync();
        Assert.Equal(2, module.Initializations);
        Assert.Equal(0, module.Activations);
    }

    [Fact]
    public async Task LegacyModuleStopsOnlyWhenUsedOrForced()
    {
        var module = new Module();
        var lifecycle = new PluginLifecycle(module, new Context());
        await lifecycle.EnsureInitializedAsync();
        await lifecycle.StopAsync();
        Assert.Equal(0, module.Stops);
        lifecycle.MarkUsed();
        await lifecycle.StopAsync();
        await lifecycle.StopAsync(force: true);
        Assert.Equal(2, module.Stops);
    }
}
