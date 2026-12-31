using System.Security.Cryptography;
using Shortpad.Contracts.Mcp;
using Shortpad.Services.Actions;

namespace Shortpad.Services.Mcp;

internal sealed class SequenceExecutionRegistry
{
    private sealed class Entry
    {
        internal readonly CancellationTokenSource Cancellation = new();
        internal McpExecutionStatus Status = new("running", "ok");
        internal long FinishedAt;
    }

    private readonly object gate = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

    internal McpCommandResult Start(Func<Action<SequenceStepUpdate>, CancellationToken, Task<bool>> run)
    {
        lock (gate)
        {
            long now = Environment.TickCount64;
            foreach (var key in entries.Where(x => x.Value.FinishedAt != 0 && now - x.Value.FinishedAt > 300_000)
                .Select(x => x.Key).ToArray()) entries.Remove(key);
            if (entries.Count >= 256 || entries.Values.Count(x => x.FinishedAt == 0) >= 32)
                return new("failed", "busy", "组合动作执行记录已满，请稍后重试。");
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
            var entry = new Entry();
            entries.Add(id, entry);
            _ = Task.Run(async () =>
            {
                string status = "failed", code = "execution_failed";
                try
                {
                    bool failedStep = false;
                    void Report(SequenceStepUpdate update)
                    {
                        lock (gate)
                        {
                            if (update.State == SequenceStepState.Failed) failedStep = true;
                            var previous = entry.Status;
                            entry.Status = previous with
                            {
                                CurrentStep = update.Number,
                                Dispatched = previous.Dispatched + (update.State == SequenceStepState.Dispatched ? 1 : 0)
                            };
                        }
                    }
                    bool ok = await run(Report, entry.Cancellation.Token);
                    if (ok) { status = "completed"; code = "ok"; }
                    else if (failedStep) code = "step_failed";
                }
                catch (OperationCanceledException) when (entry.Cancellation.IsCancellationRequested)
                { status = "cancelled"; code = "cancelled"; }
                catch (Exception) { }
                finally
                {
                    lock (gate)
                    {
                        entry.Status = entry.Status with { Status = status, Code = code };
                        entry.FinishedAt = Environment.TickCount64;
                        entry.Cancellation.Dispose();
                    }
                }
            });
            return new("running", "ok", "组合动作已开始，可查询执行状态。", id);
        }
    }

    internal McpExecutionStatus GetStatus(string? id)
    {
        lock (gate) return Find(id) is { } entry ? entry.Status : new("failed", "invalid_execution_id");
    }

    internal McpExecutionStatus Cancel(string? id)
    {
        lock (gate)
        {
            if (Find(id) is not { } entry) return new("failed", "invalid_execution_id");
            if (entry.FinishedAt == 0)
            {
                entry.Cancellation.Cancel();
                entry.Status = entry.Status with { Status = "cancelling", Code = "cancel_requested" };
            }
            return entry.Status;
        }
    }

    private Entry? Find(string? id)
    {
        if (string.IsNullOrEmpty(id) || !entries.TryGetValue(id, out var entry)) return null;
        if (entry.FinishedAt != 0 && Environment.TickCount64 - entry.FinishedAt > 300_000)
        { entries.Remove(id); return null; }
        return entry;
    }
}
