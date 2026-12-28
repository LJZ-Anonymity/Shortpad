using System.IO;

namespace Shortpad.Contracts.Plugins;

// Optional, explicitly selected plugin operations. The host supplies the window snapshot.
public interface IPluginActions
{
    IReadOnlyList<PluginActionDefinition> GetActions();
    Task<bool> InvokeActionAsync(PluginActionInvocation invocation);
}

public sealed record PluginActionDefinition(string Id, string Name, string? ArgumentHint = null);
public sealed record PluginWindowTarget(long Handle, int ProcessId, long ProcessStartUtcTicks);
public sealed record PluginActionInvocation(string ActionId, string? Argument, PluginWindowTarget? Target);

public static class PluginActionDispatcher
{
    public static PluginActionDefinition[] Validate(IReadOnlyList<PluginActionDefinition>? actions)
    {
        if (actions is null || actions.Count > 100 || actions.Any(a => a is null ||
            string.IsNullOrWhiteSpace(a.Id) || a.Id.Length > 128 ||
            string.IsNullOrWhiteSpace(a.Name) || a.Name.Length > 256 ||
            (a.ArgumentHint?.Length ?? 0) > 256) ||
            actions.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != actions.Count)
            throw new InvalidDataException("插件动作清单无效。");
        return actions.ToArray();
    }

    public static Task<bool> InvokeAsync(IPluginActions actions, PluginActionInvocation request)
    {
        if ((request.Argument?.Length ?? 0) > 4096 || !Validate(actions.GetActions()).Any(a => a.Id == request.ActionId))
            return Task.FromResult(false);
        return actions.InvokeActionAsync(request);
    }
}
