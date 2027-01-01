using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Plugins;

namespace Shortpad.PluginHost.Core;

public static class PluginHostRuntime
{
    public static async Task RunAsync(Stream stream, IPluginModule module, PluginHostContext context,
        Func<Func<Task>, Task> schedule, Action<string>? log = null)
    {
        var lifecycle = new PluginLifecycle(module, context);
        var dispatcher = new PluginCommandDispatcher(module, context, lifecycle, log);
        using var connection = new HostEnvelopeConnection(stream);
        await PluginCommandSession.RunAsync(
            connection,
            async (request, control) =>
            {
                HostResult? result = null;
                await schedule(async () => result = await dispatcher.ExecuteAsync(request, control))
                    .ConfigureAwait(false);
                return result!;
            },
            context.AttachOutbox,
            async () =>
            {
                try { await schedule(() => lifecycle.StopAsync()).WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); }
                finally { context.DetachOutbox(); }
            },
            log).ConfigureAwait(false);
    }
}
