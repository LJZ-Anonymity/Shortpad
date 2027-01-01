using System.Diagnostics;

namespace Shortpad.Platform.Launching;

public sealed class SystemTerminalLauncher : ITerminalLauncher
{
    public async Task StartAsync(string command, bool runAsAdmin, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = TerminalCommand.Create(command, runAsAdmin);
        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var process = Process.Start(info) ?? throw new InvalidOperationException("终端进程未启动。");
        }, cancellationToken);
    }
}
