using System.Threading.Channels;

namespace Shortpad.Input;

// 钩子回调必须立即返回。由单一读取者保持旧按钮处理器的顺序，
// 同时不阻塞钩子线程。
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

    // 此处绝不等待：处理器可能正在等待 UI 线程响应。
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
