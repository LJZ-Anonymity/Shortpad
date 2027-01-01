namespace Shortpad.PluginHost.Core;

public sealed class PluginActionControl(string requestId, Action<string>? log = null)
{
    private readonly object gate = new();
    private readonly CancellationTokenSource cancellation = new();
    private readonly TaskCompletionSource<bool> capability = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool completing, completed, requested;
    private Task? cancelCallbacks;
    public string RequestId { get; } = requestId;
    public bool IsCompleted { get { lock (gate) return completed; } }
    public CancellationToken Token => cancellation.Token;
    public void SetCancelable(bool supported) => capability.TrySetResult(supported);
    public async Task CompleteAsync()
    {
        Task? callbacks;
        lock (gate)
        {
            completing = true;
            capability.TrySetResult(false);
            callbacks = cancelCallbacks;
        }
        try
        {
            if (callbacks is not null) await callbacks.ConfigureAwait(false);
        }
        catch (Exception ex) { log?.Invoke($"取消回调失败：{ex.GetType().Name}"); }
        finally { cancellation.Dispose(); lock (gate) completed = true; }
    }
    public async Task<bool> RequestCancelAsync()
    {
        if (!await capability.Task.ConfigureAwait(false)) return false;
        lock (gate)
        {
            if (completing || completed || requested) return false;
            requested = true;
            // CancelAsync sets the token but runs arbitrary plugin callbacks asynchronously.
            cancelCallbacks = cancellation.CancelAsync();
            return true;
        }
    }
}
