namespace Shortpad.Platform.Files;

public interface IExplorerVerbStore
{
    string? ReadOwner();
    string? ReadCommand();
    void Write(string command, string executable, string owner);
    void Delete();
}
