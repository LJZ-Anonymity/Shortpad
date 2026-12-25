using System;
using System.Threading;
using System.Threading.Tasks;

namespace Shortpad.Helpers.Common
{
    /// <summary>
    /// A window-scoped, single-flight query pipeline. Lookup runs in the background;
    /// publication continues on the caller's captured synchronization context.
    /// </summary>
    internal sealed class DebouncedQueryCoordinator<TResult>
    {
        internal const int DefaultDelayMilliseconds = 100;

        private readonly object _sync = new();
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly Func<CancellationToken, Task> _delay;
        private CancellationTokenSource? _active;
        private long _generation;

        internal DebouncedQueryCoordinator(Func<CancellationToken, Task>? delay = null)
        {
            _delay = delay ?? (token => Task.Delay(DefaultDelayMilliseconds, token));
        }

        internal async Task RunAsync(
            string keyword,
            Func<string, CancellationToken, TResult> lookup,
            Action<TResult> publish, bool immediate = false)
        {
            CancellationTokenSource source;
            long generation;
            lock (_sync)
            {
                _active?.Cancel();
                _active = source = new CancellationTokenSource();
                generation = ++_generation;
            }

            var token = source.Token;
            try
            {
                if (!immediate) await _delay(token);
                await _gate.WaitAsync(token);
                TResult result;
                try
                {
                    // An older non-cooperative lookup may still be running. The gate
                    // prevents an overlap, and the generation check rejects its result.
                    result = await Task.Run(() => lookup(keyword, token), token);
                }
                finally
                {
                    _gate.Release();
                }

                lock (_sync)
                {
                    if (_generation == generation && _active == source && !token.IsCancellationRequested)
                        publish(result);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Superseded or closed.
            }
            catch (Exception) when (!IsCurrent(source, generation))
            {
                // A stale provider failure must not surface in the newer query.
            }
            finally
            {
                lock (_sync)
                {
                    if (_active == source)
                        _active = null;
                    // Each invocation owns its CTS until its lookup has completed.
                    source.Dispose();
                }
            }
        }

        internal void Cancel()
        {
            lock (_sync)
            {
                ++_generation;
                _active?.Cancel();
                _active = null;
            }
        }

        private bool IsCurrent(CancellationTokenSource source, long generation)
        {
            lock (_sync)
                return _active == source && _generation == generation;
        }
    }
}
