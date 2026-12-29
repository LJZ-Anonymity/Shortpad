using System.IO;

namespace Shortpad.Contracts.Plugins;

// 可选的、需用户显式选择的插件操作；宿主负责提供窗口快照。
public interface IPluginActions
{
    IReadOnlyList<PluginActionDefinition> GetActions();
    Task<bool> InvokeActionAsync(PluginActionInvocation invocation);
}

public sealed record PluginActionDefinition(string Id, string Name, string? ArgumentHint = null)
{
    // Optional descriptor; keep the original constructor/deconstruction ABI for existing SDK binaries.
    public PluginActionParameter? Parameter { get; init; }
    public PluginActionExecutionKind ExecutionKind { get; init; }
}
/// <summary>Optional structured outcomes and cooperative cancellation for declared named actions.</summary>
public interface IPluginActionExecution
{
    Task<PluginActionOutcome> ExecuteActionAsync(PluginActionInvocation invocation, CancellationToken cancellationToken);
}

public enum PluginActionExecutionKind { Legacy, Result, Cancellable }
public enum PluginActionCompletion { Completed, Failed, Cancelled }
public sealed record PluginActionOutcome(PluginActionCompletion Completion, string? Message = null);

public enum PluginActionParameterKind { Text, Boolean, Integer, Choice }
public sealed record PluginActionParameter(PluginActionParameterKind Kind, bool Required = false,
    string? DefaultValue = null, int? Minimum = null, int? Maximum = null,
    IReadOnlyList<string>? Choices = null);
public sealed record PluginWindowTarget(long Handle, int ProcessId, long ProcessStartUtcTicks);
public sealed record PluginActionInvocation(string ActionId, string? Argument, PluginWindowTarget? Target);

public static class PluginActionDispatcher
{
    public static PluginActionDefinition[] Validate(IReadOnlyList<PluginActionDefinition>? actions)
    {
        if (actions is null || actions.Count > 100 || actions.Any(a => a is null ||
            string.IsNullOrWhiteSpace(a.Id) || a.Id.Length > 128 ||
            string.IsNullOrWhiteSpace(a.Name) || a.Name.Length > 256 ||
            (a.ArgumentHint?.Length ?? 0) > 256 || !ValidParameter(a.Parameter) || !Enum.IsDefined(a.ExecutionKind)) ||
            actions.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != actions.Count)
            throw new InvalidDataException("插件动作清单无效。");
        return actions.ToArray();
    }

    public static async Task<bool> InvokeAsync(IPluginActions actions, PluginActionInvocation request)
        => (await ExecuteAsync(actions, request)).Completion == PluginActionCompletion.Completed;

    public static PluginActionDefinition[] ValidateForPlugin(IPluginActions actions)
    {
        var definitions = Validate(actions.GetActions());
        if (definitions.Any(a => a.ExecutionKind != PluginActionExecutionKind.Legacy) && actions is not IPluginActionExecution)
            throw new InvalidDataException("插件声明了未实现的执行契约。");
        return definitions;
    }

    public static async Task<PluginActionOutcome> ExecuteAsync(IPluginActions actions, PluginActionInvocation request,
        CancellationToken cancellationToken = default, Action<bool>? setCancelable = null)
    {
        var definition = ValidateForPlugin(actions).SingleOrDefault(a => a.Id == request.ActionId);
        if (definition is null || !IsArgumentValid(definition, request.Argument))
        {
            setCancelable?.Invoke(false);
            return new(PluginActionCompletion.Failed, "插件动作参数或标识无效。");
        }
        bool cancellable = definition.ExecutionKind == PluginActionExecutionKind.Cancellable;
        setCancelable?.Invoke(cancellable);
        if (definition.ExecutionKind == PluginActionExecutionKind.Legacy)
            return new(await actions.InvokeActionAsync(request) ? PluginActionCompletion.Completed : PluginActionCompletion.Failed);
        // Only cancellable definitions see a live token; result-only plugins retain ordinary execution semantics.
        var token = cancellable ? cancellationToken : CancellationToken.None;
        PluginActionOutcome outcome;
        try { outcome = await ((IPluginActionExecution)actions).ExecuteActionAsync(request, token); }
        catch (OperationCanceledException) when (cancellable && token.IsCancellationRequested)
        { return new(PluginActionCompletion.Cancelled); }
        if (outcome is null || !Enum.IsDefined(outcome.Completion) || (outcome.Message?.Length ?? 0) > 512 ||
            (outcome.Completion == PluginActionCompletion.Cancelled && (!cancellable || !token.IsCancellationRequested)))
            return new(PluginActionCompletion.Failed, "插件返回了无效执行结果。");
        return outcome;
    }

    public static bool IsArgumentValid(PluginActionDefinition action, string? value)
    {
        if ((value?.Length ?? 0) > 4096) return false;
        var p = action.Parameter;
        if (p is null) return true; // legacy unrestricted string
        if (string.IsNullOrEmpty(value)) return !p.Required;
        return p.Kind switch
        {
            PluginActionParameterKind.Text => true,
            PluginActionParameterKind.Boolean => value is "true" or "false",
            PluginActionParameterKind.Integer => int.TryParse(value, System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out var number) &&
                (!p.Minimum.HasValue || number >= p.Minimum) && (!p.Maximum.HasValue || number <= p.Maximum),
            PluginActionParameterKind.Choice => p.Choices?.Contains(value, StringComparer.Ordinal) == true,
            _ => false
        };
    }

    private static bool ValidParameter(PluginActionParameter? p)
    {
        if (p is null) return true;
        if (!Enum.IsDefined(p.Kind) ||
            (p.Kind != PluginActionParameterKind.Integer && (p.Minimum.HasValue || p.Maximum.HasValue)) ||
            (p.Minimum.HasValue && p.Maximum.HasValue && p.Minimum > p.Maximum) ||
            (p.Kind != PluginActionParameterKind.Choice && p.Choices is not null) ||
            (p.Kind == PluginActionParameterKind.Choice && (p.Choices is null ||
                p.Choices.Count is < 1 or > 32 || p.Choices.Any(c => string.IsNullOrWhiteSpace(c) || c.Length > 128) ||
                p.Choices.Distinct(StringComparer.Ordinal).Count() != p.Choices.Count)))
            return false;
        return p.DefaultValue is null || IsArgumentValid(new("", "") { Parameter = p }, p.DefaultValue);
    }
}
