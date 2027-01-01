using Shortpad.Contracts.Models;
using Shortpad.Actions;
using Xunit;

namespace Shortpad.Actions.Tests;

public sealed class ActionSequenceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[null]")]
    [InlineData("[\"not-an-id\"]")]
    public async Task MalformedSequencesAreRejectedWithoutDispatch(string? location)
    {
        Assert.False(ActionSequenceFormat.TryDecode(location, out var ids));
        Assert.Empty(ids);
        var runner = new ActionSequenceRunner(_ => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException());
        Assert.False(await runner.RunAsync(new ButtonData { ActionUid = Id(), Location = location! }, default));
    }

    [Fact]
    public void OversizedSequenceIsRejectedBeforeParsing()
    {
        Assert.False(ActionSequenceFormat.TryDecode(new string(' ', 8193), out _));
        Assert.False(ActionSequenceFormat.TryDecode(
            System.Text.Json.JsonSerializer.Serialize(Enumerable.Repeat(Id(), 101)), out _));
        var expected = new[] { Id(), Id() };
        Assert.True(ActionSequenceFormat.TryDecode(ActionSequenceFormat.Encode(expected), out var actual));
        Assert.Equal(expected, actual);
    }

    private static string Id() => Guid.NewGuid().ToString("N");

    [Fact]
    public void IdentityIndexRejectsDuplicateAndInvalidIds()
    {
        string unique = Id(), duplicate = Id();
        var index = new ActionIdentityIndex(new[]
        {
            (new ButtonData { ActionUid = unique, ButtonID = 12 }, "common"),
            (new ButtonData { ActionUid = duplicate, ButtonID = 13 }, "common"),
            (new ButtonData { ActionUid = duplicate, ButtonID = 14 }, "other"),
            (new ButtonData { ActionUid = "invalid", ButtonID = 15 }, "other")
        });
        Assert.Equal((12, "common"), index.Find(unique));
        Assert.Null(index.Find(duplicate));
        Assert.Null(index.Find("invalid"));
    }

    private static ButtonData Sequence(string id, params string[] children) => new()
    {
        ActionUid = id, ActionType = ActionType.ActionSequence,
        Location = ActionSequenceFormat.Encode(children)
    };

    [Fact]
    public async Task RunsInOrderAndStopsAtRejectedChild()
    {
        var a = Id(); var b = Id(); var c = Id();
        var seen = new List<string>();
        var runner = new ActionSequenceRunner(id => new(new ButtonData
            { ActionUid = id, ActionType = ActionType.LoadPlugin }, "test"),
            (child, _) => { seen.Add(child.Data.ActionUid); return Task.FromResult(child.Data.ActionUid != b); });
        Assert.False(await runner.RunAsync(Sequence(Id(), a, b, c), default));
        Assert.Equal(new[] { a, b }, seen);
    }

    [Fact]
    public async Task ReportsTriggeredAndFailedStepsWithoutRunningLaterSteps()
    {
        var a = Id(); var b = Id(); var c = Id();
        var updates = new List<SequenceStepUpdate>();
        var runner = new ActionSequenceRunner(id => new(new ButtonData
            { ActionUid = id, Title = id, ActionType = ActionType.OpenFile }, "test"),
            (child, _) => Task.FromResult(child.Data.ActionUid != b), updates.Add);
        Assert.False(await runner.RunAsync(Sequence(Id(), a, b, c), default));
        Assert.Equal(new[] { SequenceStepState.Started, SequenceStepState.Dispatched,
            SequenceStepState.Started, SequenceStepState.Failed }, updates.Select(x => x.State));
        Assert.Equal(b, updates[^1].Title);
        Assert.False(string.IsNullOrEmpty(updates[^1].Reason));
    }

    [Fact]
    public async Task RejectsMissingChangedAndCyclicReferences()
    {
        var root = Id(); var child = Id();
        var nested = Sequence(child, root);
        var runner = new ActionSequenceRunner(id => id == child ? new(nested, "test") :
            id == root ? new(Sequence(root, child), "test") : null,
            (_, _) => throw new InvalidOperationException("No leaf should run"));
        Assert.False(await runner.RunAsync(Sequence(root, child), default));
        Assert.False(await runner.RunAsync(Sequence(Id(), Id()), default));
        var changed = new ActionSequenceRunner(_ => new(new ButtonData { ActionUid = Id() }, "test"),
            (_, _) => throw new InvalidOperationException());
        Assert.False(await changed.RunAsync(Sequence(Id(), Id()), default));
    }

    [Fact]
    public async Task CancellationPreventsDispatch()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        var runner = new ActionSequenceRunner(_ => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(Sequence(Id(), Id()), source.Token));
    }

    [Fact]
    public void FormatRejectsInvalidOrExcessiveReferences()
    {
        Assert.Throws<ArgumentException>(() => ActionSequenceFormat.Encode([]));
        Assert.Throws<ArgumentException>(() => ActionSequenceFormat.Encode(["command"]));
        Assert.Throws<ArgumentException>(() => ActionSequenceFormat.Encode(Enumerable.Repeat(Id(), 101)));
        var ids = new[] { Id(), Id() };
        Assert.Equal(ids, ActionSequenceFormat.Decode(ActionSequenceFormat.Encode(ids)));
    }

    [Fact]
    public async Task InlineStepsRunWithoutGlobalActionsAndReferencesStillResolve()
    {
        string reference = Id(), inlineId = Id();
        var inline = new ButtonData { ActionUid = inlineId, ActionType = ActionType.TextSnippet,
            Title = "片段", Location = "内容", Data1 = "copy" };
        string location = SequenceSteps.Encode([new(null, inline), new(reference, null)]);
        var seen = new List<string>();
        var runner = new ActionSequenceRunner(id => id == reference
            ? new(new ButtonData { ActionUid = id, ActionType = ActionType.OpenFile }, "common") : null,
            (child, _) => { seen.Add(child.Data.ActionUid); return Task.FromResult(true); });
        Assert.True(await runner.RunAsync(new ButtonData { ActionUid = Id(), Location = location! }, default));
        Assert.Equal(new[] { inlineId, reference }, seen);
    }

    [Fact]
    public void InlineFormatRejectsAmbiguousAndNestedSteps()
    {
        var data = new ButtonData { ActionUid = Id(), ActionType = ActionType.OpenFile, Location = "file" };
        Assert.Throws<ArgumentException>(() => SequenceSteps.Encode([new(Id(), data)]));
        data.ActionType = ActionType.ActionSequence;
        Assert.Throws<ArgumentException>(() => SequenceSteps.Encode([new(null, data)]));
        Assert.True(SequenceSteps.TryDecode(ActionSequenceFormat.Encode([Id()]), out var legacy));
        Assert.Null(legacy[0].Inline);
    }

}
