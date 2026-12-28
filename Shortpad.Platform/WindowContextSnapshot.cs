namespace Shortpad.Input;

// 由平台适配器发布；使用方直接读取最近一次快照，无需调用系统或 UI。
public sealed record WindowContextSnapshot(long WindowIdentity, long Revision, bool Allowed, string? Scene);

public interface IWindowContextSource
{
    WindowContextSnapshot Read();
}

public sealed class WindowContextSnapshotStore : IWindowContextSource
{
    private WindowContextSnapshot current = new(0, 0, false, null);
    public WindowContextSnapshot Read() => Volatile.Read(ref current);
    public void Publish(WindowContextSnapshot snapshot) => Volatile.Write(ref current, snapshot);
    public void Invalidate(long revision) => Publish(new(0, revision, false, null));
}
