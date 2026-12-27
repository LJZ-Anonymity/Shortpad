using System.Threading.Channels;

namespace Shortpad.Input;

// Hook callbacks must return promptly. A single reader preserves the order of
// the legacy button handlers without blocking the hook thread.
internal sealed class OrderedInputQueue
{
    private readonly Channel<Action> channel = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions
    {
        SingleReader = true,
        AllowSynchronousContinuations = false
    });
    private readonly Action<Exception> onError;
    private int stopped;

    internal OrderedInputQueue(Action<Exception> onError)
    {
        this.onError = onError;
        Completion = Task.Run(ReadAsync);
    }

    internal Task Completion { get; }
    internal bool Post(Action action) => Volatile.Read(ref stopped) == 0 && channel.Writer.TryWrite(action);

    // Never wait here. A handler may be waiting for the UI thread to respond.
    internal void Stop()
    {
        Interlocked.Exchange(ref stopped, 1);
        channel.Writer.TryComplete();
    }

    private async Task ReadAsync()
    {
        await foreach (var action in channel.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            if (Volatile.Read(ref stopped) != 0) continue;
            try { action(); }
            catch (Exception ex) { onError(ex); }
        }
    }
}
