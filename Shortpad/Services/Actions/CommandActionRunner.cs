using Shortpad.Actions;
using Shortpad.Contracts.Models;
using Shortpad.Platform.Launching;

namespace Shortpad.Services.Actions;

internal static class CommandActionRunner
{
    private static readonly CommandAction Action = new(new SystemTerminalLauncher());

    internal static bool IsValid(string? command) => TerminalCommand.IsValid(command);

    internal static Task RunAsync(ButtonData data, CancellationToken cancellationToken = default) =>
        Action.RunAsync(data, cancellationToken);
}
