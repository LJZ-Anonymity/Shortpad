namespace Shortpad.Platform.Input;

public interface IGlobalInputSession : IDisposable
{
    InputCapabilities Capabilities { get; }
    Task Completion { get; }
    Task StartAsync();
}
