namespace Shortpad.Input;

// 使暂停前捕获的工作失效，即使用户在该工作执行前已恢复。
internal sealed class InputInteractionGate
{
    private long generation;
    internal long Capture() => Interlocked.Read(ref generation);
    internal void Invalidate() => Interlocked.Increment(ref generation);
    internal bool IsCurrent(long captured, bool paused) => !paused && captured == Capture();
}
