using Shortpad.Contracts.Models;

namespace Shortpad.Actions;

public static class AuthorizedSequenceRunner
{
    public static async Task<bool> RunAsync(ButtonData root, Func<string, SequenceAction?> resolve,
        Func<bool> authorized, Func<SequenceAction, bool> canRun,
        Func<SequenceAction, CancellationToken, Task<bool>> dispatch, Action<SequenceStepUpdate> report,
        CancellationToken token)
    {
        if (!SequenceSteps.TryDecode(root.Location, out var steps) || steps.Any(s => s.Inline != null)) return false;
        var approved = new Dictionary<string, SequenceAction>(StringComparer.Ordinal);
        SequenceAction? Resolve(string uid)
        {
            token.ThrowIfCancellationRequested();
            if (!authorized() || resolve(uid) is not { } child || child.Data.ActionUid != uid ||
                string.IsNullOrEmpty(child.Table) || child.Data.ActionType is not (ActionType.OpenFile or
                ActionType.OpenWebsite or ActionType.OpenUwpApp or ActionType.OpenUri) || !canRun(child)) return null;
            if (approved.TryGetValue(uid, out var original) && !canRun(original)) return null;
            return child;
        }

        // 先检查全部引用，执行前再复核权限和原始内容。
        int number = 0;
        foreach (var step in steps)
        {
            number++;
            if (step.ReferenceId == null || Resolve(step.ReferenceId) is not { } child)
            {
                report(new(number, "不可用步骤", SequenceStepState.Failed, "步骤不支持或未获准执行。"));
                return false;
            }
            approved[step.ReferenceId] = child;
        }
        var runner = new ActionSequenceRunner(Resolve, (child, ct) =>
        {
            var current = Resolve(child.Data.ActionUid);
            return current == null ? Task.FromResult(false) : dispatch(current, ct);
        }, report);
        return await runner.RunAsync(root, token);
    }
}
