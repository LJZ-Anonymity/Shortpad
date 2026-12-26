namespace Shortpad.Search;

/// <summary>Shares one load per generation. Failed loads can be retried.</summary>
public sealed class AsyncSnapshotCache<T>(Func<Task<T>> load) where T : class
{
    private readonly object gate = new();
    private Task<T>? current;
    private long generation;

    public void Invalidate()
    {
        lock (gate) { generation++; current = null; }
    }

    public bool TryGet(out T? value)
    {
        lock (gate)
        {
            value = current?.IsCompletedSuccessfully == true ? current.Result : null;
            return value != null;
        }
    }

    public async Task<T> GetAsync()
    {
        while (true)
        {
            Task<T> task;
            long version;
            lock (gate)
            {
                version = generation;
                task = current ??= Task.Run(load);
            }
            T result;
            try { result = await task.ConfigureAwait(false); }
            catch
            {
                lock (gate)
                {
                    if (generation != version) continue;
                    if (current == task) current = null;
                }
                throw;
            }
            lock (gate) if (generation == version) return result;
        }
    }
}
