namespace Shortpad.Platform.Applications;

public sealed record ExecutableApplication(string Name, string Location);

public interface IExecutableApplicationSource
{
    IEnumerable<ExecutableApplication> ReadRegistered();
    IEnumerable<ExecutableApplication> ReadStartMenu();
}
