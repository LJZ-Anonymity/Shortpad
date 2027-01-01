using Shortpad.Contracts.Models;
using Shortpad.Platform.Launching;

namespace Shortpad.Actions;

public sealed class CommandAction(ITerminalLauncher launcher)
{
    public Task RunAsync(ButtonData data, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string command = data.Location ?? string.Empty;
        if (!TerminalCommand.IsValid(command)) throw new ArgumentException("请输入单行命令。", nameof(data));
        bool admin = bool.TryParse(data.Data1, out bool elevated) && elevated;
        return launcher.StartAsync(command, admin, cancellationToken);
    }
}
