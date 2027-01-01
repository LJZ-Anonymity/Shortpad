namespace Shortpad.Input.SharpHook;

public static class HookStartup
{
    public static async Task WaitAsync(Task enabled, Task lifetime, TimeSpan timeout)
    {
        using var timer = new CancellationTokenSource();
        var delay = Task.Delay(timeout, timer.Token);
        try
        {
            var first = await Task.WhenAny(enabled, lifetime, delay);
            if (first == lifetime)
            {
                await lifetime;
                throw new InvalidOperationException("全局输入在启动完成前停止。");
            }
            if (first != enabled) throw new TimeoutException("全局输入启动超时。");
            await enabled;
            if (lifetime.IsCompleted)
            {
                await lifetime;
                throw new InvalidOperationException("全局输入启动后立即停止。");
            }
        }
        finally { timer.Cancel(); }
    }
}
