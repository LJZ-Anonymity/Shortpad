using System.Text.Json;
using Shortpad.Contracts.Models;

namespace Shortpad.Services.Actions;

internal static class ActionSequenceFormat
{
    internal static string Encode(IEnumerable<string> ids)
    {
        var values = ids.ToArray();
        if (values.Length is < 1 or > 100 || values.Any(id => !Guid.TryParseExact(id, "N", out _)))
            throw new ArgumentException("请选择 1 至 100 个有效动作。");
        return JsonSerializer.Serialize(values);
    }

    internal static string[] Decode(string? value)
    {
        if (!TryDecode(value, out var ids)) throw new FormatException("组合动作数据无效。");
        return ids;
    }

    internal static bool TryDecode(string? value, out string[] ids)
    {
        ids = [];
        // 100 个 N 格式 GUID 的正常 JSON 远小于此限制。
        if (string.IsNullOrWhiteSpace(value) || value.Length > 8192) return false;
        try
        {
            var parsed = JsonSerializer.Deserialize<string[]>(value);
            if (parsed == null || parsed.Length is < 1 or > 100 ||
                parsed.Any(id => !Guid.TryParseExact(id, "N", out _))) return false;
            ids = parsed;
            return true;
        }
        catch (JsonException) { return false; }
    }
}

internal sealed record SequenceAction(ButtonData Data, string Table);

internal enum SequenceStepState { Started, Dispatched, Failed }
internal sealed record SequenceStepUpdate(int Number, string Title, SequenceStepState State, string? Reason = null);

internal sealed class ActionIdentityIndex
{
    private readonly Dictionary<string, (int ButtonId, string Table)> locations;

    internal ActionIdentityIndex(IEnumerable<(ButtonData Data, string TableName)> actions)
    {
        locations = actions.Where(x => Guid.TryParseExact(x.Data.ActionUid, "N", out _))
            .GroupBy(x => x.Data.ActionUid, StringComparer.Ordinal).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => (g.First().Data.ButtonID, g.First().TableName), StringComparer.Ordinal);
    }

    internal (int ButtonId, string Table)? Find(string uid) =>
        locations.TryGetValue(uid, out var location) ? location : null;
}

// 派发前立即解析每个步骤。序列绝不会向子步骤授予权限。
internal sealed class ActionSequenceRunner(Func<string, SequenceAction?> resolve,
    Func<SequenceAction, CancellationToken, Task<bool>> dispatch, Action<SequenceStepUpdate>? report = null)
{
    internal async Task<bool> RunAsync(ButtonData root, CancellationToken token)
    {
        var active = new HashSet<string>(StringComparer.Ordinal);
        int count = 0;
        async Task<bool> Run(ButtonData sequence, int depth)
        {
            token.ThrowIfCancellationRequested();
            if (depth > 8 || string.IsNullOrWhiteSpace(sequence.ActionUid) || !active.Add(sequence.ActionUid))
            {
                report?.Invoke(new(count, sequence.Title ?? "组合动作", SequenceStepState.Failed, "组合循环引用或嵌套过深。"));
                return false;
            }
            try
            {
                if (!ActionSequenceFormat.TryDecode(sequence.Location, out var ids))
                {
                    report?.Invoke(new(count, sequence.Title ?? "组合动作", SequenceStepState.Failed, "组合数据无效。"));
                    return false;
                }
                foreach (string id in ids)
                {
                    token.ThrowIfCancellationRequested();
                    if (++count > 100 || resolve(id) is not { } child || child.Data.ActionUid != id)
                    {
                        report?.Invoke(new(count, "动作不可用", SequenceStepState.Failed, "动作已删除、标识改变或步骤过多。"));
                        return false;
                    }
                    if (child.Data.ActionType == ActionType.ActionSequence)
                    {
                        if (!await Run(child.Data, depth + 1)) return false;
                    }
                    else
                    {
                        string title = child.Data.Title ?? "未命名动作";
                        report?.Invoke(new(count, title, SequenceStepState.Started));
                        try
                        {
                            if (!await dispatch(child, token))
                            {
                                report?.Invoke(new(count, title, SequenceStepState.Failed, "动作未能触发，请检查目标及权限。"));
                                return false;
                            }
                        }
                        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                        catch (Exception ex)
                        {
                            report?.Invoke(new(count, title, SequenceStepState.Failed, "动作执行请求失败（" + ex.GetType().Name + "）。"));
                            return false;
                        }
                        report?.Invoke(new(count, title, SequenceStepState.Dispatched));
                    }
                }
                return true;
            }
            finally { active.Remove(sequence.ActionUid); }
        }
        return await Run(root, 0);
    }
}
