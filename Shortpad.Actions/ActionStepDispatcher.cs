using Shortpad.Contracts.Launching;
using Shortpad.Contracts.Models;

namespace Shortpad.Actions;

public sealed class ActionStepDispatcher(
    IActionLauncher launcher,
    Func<ButtonData, CancellationToken, Task<bool>> command,
    Func<ButtonData, CancellationToken, Task<bool>> text,
    Func<ButtonData, CancellationToken, Task<bool>> plugin,
    Func<ButtonData, CancellationToken, Task<bool>> page)
{
    public async Task<bool> DispatchAsync(ButtonData data, bool literalFileTargets, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (LaunchActionRunner.TryGetKind(data.ActionType, out _))
            return (await new LaunchActionRunner(launcher).RunAsync(data, literalFileTargets, false, token)).Success;

        return data.ActionType switch
        {
            ActionType.ExecuteCommand => await command(data, token),
            ActionType.TextSnippet => await text(data, token),
            ActionType.LoadPlugin => await plugin(data, token),
            ActionType.OpenActionPage => await page(data, token),
            _ => false
        };
    }
}
