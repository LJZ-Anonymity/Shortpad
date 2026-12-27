namespace Shortpad.Input;

// Invalidates work captured before a pause, even if the user resumes before it runs.
internal sealed class InputInteractionGate
{
    private long generation;
    internal long Capture() => Interlocked.Read(ref generation);
    internal void Invalidate() => Interlocked.Increment(ref generation);
    internal bool IsCurrent(long captured, bool paused) => !paused && captured == Capture();
}
