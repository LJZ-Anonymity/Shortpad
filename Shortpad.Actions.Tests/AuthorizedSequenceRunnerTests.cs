using Shortpad.Contracts.Models;
using Shortpad.Actions;
using Xunit;

namespace Shortpad.Actions.Tests;

public sealed class AuthorizedSequenceRunnerTests
{
    [Fact]
    public async Task RevokedOrChangedStepStopsBeforeDispatch()
    {
        string first = Guid.NewGuid().ToString("N"), second = Guid.NewGuid().ToString("N");
        var root = new ButtonData { ActionUid = Guid.NewGuid().ToString("N"),
            ActionType = ActionType.ActionSequence, Location = ActionSequenceFormat.Encode([first, second]) };
        var actions = new Dictionary<string, SequenceAction>
        {
            [first] = Make(first), [second] = Make(second)
        };
        int dispatched = 0;
        bool result = await AuthorizedSequenceRunner.RunAsync(root, id => actions.GetValueOrDefault(id), () => true,
            child => actions[child.Data.ActionUid].Data.Title == child.Data.Title,
            (_, _) =>
            {
                dispatched++;
                actions[second] = Make(second, "已修改");
                return Task.FromResult(true);
            }, _ => { }, default);
        Assert.False(result);
        Assert.Equal(1, dispatched);
    }

    [Theory]
    [InlineData(ActionType.ExecuteCommand)]
    [InlineData(ActionType.LoadPlugin)]
    [InlineData(ActionType.ActionSequence)]
    public async Task UnsupportedChildrenNeverDispatch(ActionType type)
    {
        string id = Guid.NewGuid().ToString("N");
        var root = new ButtonData { ActionUid = Guid.NewGuid().ToString("N"),
            ActionType = ActionType.ActionSequence, Location = ActionSequenceFormat.Encode([id]) };
        var child = Make(id);
        child.Data.ActionType = type;
        bool result = await AuthorizedSequenceRunner.RunAsync(root, _ => child, () => true, _ => true,
            (_, _) => throw new InvalidOperationException("不应派发"), _ => { }, default);
        Assert.False(result);
    }

    private static SequenceAction Make(string id, string title = "测试") => new(new ButtonData
    { ActionUid = id, ActionType = ActionType.OpenWebsite, Title = title }, "test");
}
