namespace Shortpad.Platform.Startup;

public interface IAutoStartStore
{
    (string? Command, bool? WindowsDisabled) Read();
    void Write(string? command);
}
