using Shortpad.Contracts.Launching;

namespace Shortpad.Platform.Applications;

public sealed record ExecutableApplication(string Name, string Location)
{
    public LaunchKind LaunchKind { get; init; } = LaunchKind.OpenFile;

    public LaunchRequest CreateLaunchRequest() => new()
    {
        Kind = LaunchKind, Location = Location, LiteralLocation = true
    };
}

public interface IExecutableApplicationSource
{
    IEnumerable<ExecutableApplication> ReadRegistered();
    IEnumerable<ExecutableApplication> ReadStartMenu();
}
