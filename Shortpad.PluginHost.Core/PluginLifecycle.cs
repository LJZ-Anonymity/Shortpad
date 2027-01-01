using Shortpad.Contracts.Plugins;

namespace Shortpad.PluginHost.Core;

// 调用方负责串行调度；初始化不得执行插件的默认动作。
public sealed class PluginLifecycle(IPluginModule module, IPluginHostContext context)
{
    private bool initialized;
    private bool needsCleanup;

    public async Task EnsureInitializedAsync()
    {
        if (initialized) return;
        if (module is IPluginInitialization initialization)
        {
            needsCleanup = true;
            try { await initialization.InitializeAsync(context); }
            catch
            {
                try { await StopAsync(); } catch { }
                throw;
            }
        }
        initialized = true;
    }

    public void MarkUsed() => needsCleanup = true;

    public async Task StopAsync(bool force = false)
    {
        if (!needsCleanup && !force) return;
        needsCleanup = false;
        initialized = false;
        await module.DeactivateAsync();
    }
}
