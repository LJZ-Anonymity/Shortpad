namespace Shortpad.Platform.Launching;

public interface ITerminalLauncher
{
    Task StartAsync(string command, bool runAsAdmin, CancellationToken cancellationToken = default);
}
