namespace Shortpad.Platform.Input;

public interface IGlobalInputSession : IDisposable
{
    Task Completion { get; }
    Task StartAsync();
}
