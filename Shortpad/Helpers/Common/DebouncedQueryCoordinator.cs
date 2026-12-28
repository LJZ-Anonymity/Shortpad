using System;
using System.Threading;
using System.Threading.Tasks;

namespace Shortpad.Helpers.Common
{
    /// <summary>
    /// 窗口级、单飞（single-flight）查询管线。查找在后台运行；
    /// 结果发布继续在调用方捕获的同步上下文上执行。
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
                    // 较旧且不响应取消的查询可能仍在运行。门控可防止
                    // 重叠，而代次检查会丢弃其结果。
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
                // 已被取代或已关闭。
            }
            catch (Exception) when (!IsCurrent(source, generation))
            {
                // 过时的查询提供者故障不得出现在较新的查询中。
            }
            finally
            {
                lock (_sync)
                {
                    if (_active == source)
                        _active = null;
                    // 每次调用持有自己的 CTS，直到对应查找完成。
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
