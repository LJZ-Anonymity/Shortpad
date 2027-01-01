namespace Shortpad.Platform.Interaction;

public interface IOpenWindowSearch
{
    OpenWindowTarget? Read(nint handle);
    IReadOnlyList<OpenWindowTarget> Snapshot(CancellationToken token);
    bool Activate(OpenWindowTarget target);
}
