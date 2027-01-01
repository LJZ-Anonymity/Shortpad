namespace Shortpad.Platform.Startup;

public interface IAutoStartStore
{
    (string? Command, bool? Disabled) Read();
    void Write(string? command);
}
