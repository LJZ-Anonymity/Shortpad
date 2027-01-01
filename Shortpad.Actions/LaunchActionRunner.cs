using Shortpad.Contracts.Launching;
using Shortpad.Contracts.Models;

namespace Shortpad.Actions;

public sealed class LaunchActionRunner(IActionLauncher launcher)
{
    public static bool TryGetKind(ActionType? type, out LaunchKind kind)
    {
        LaunchKind? mapped = type switch
        {
            ActionType.OpenFile => LaunchKind.OpenFile,
            ActionType.OpenWebsite => LaunchKind.OpenWebsite,
            ActionType.OpenUwpApp => LaunchKind.OpenUwpApp,
            ActionType.OpenUri => LaunchKind.OpenUri,
            _ => null
        };
        kind = mapped.GetValueOrDefault();
        return mapped.HasValue;
    }

    public async Task<LaunchResult> RunAsync(ButtonData data, bool literalFileTargets, bool continueOnFailure,
        CancellationToken cancellationToken = default, Action<LaunchResult>? onFailure = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetKind(data.ActionType, out var kind)) return LaunchResult.Fail("不支持的动作类型。");
        var request = ActionLaunchPlan.Create(data, kind);
        if (kind != LaunchKind.OpenFile)
        {
            var result = await launcher.LaunchAsync(request, cancellationToken);
            if (!result.Success) onFailure?.Invoke(result);
            return result;
        }

        LaunchResult? failure = null;
        foreach (var target in ActionLaunchPlan.ReadFileTargets(data.Location))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await launcher.LaunchAsync(ActionLaunchPlan.ForTarget(request, target, literalFileTargets), cancellationToken);
            if (result.Success) continue;
            onFailure?.Invoke(result);
            failure ??= result;
            if (!continueOnFailure) break;
        }
        return failure ?? LaunchResult.Ok();
    }
}
