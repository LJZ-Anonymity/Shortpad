using System.IO;
using Shortpad.Contracts.Plugins;
using Xunit;

namespace Shortpad.Tests;

public sealed class PluginActionDispatchTests
{
    private sealed class Fake : IPluginActions
    {
        public int Calls;
        public PluginActionParameter? Parameter;
        public IReadOnlyList<PluginActionDefinition> GetActions() => [new("allowed", "Allowed") { Parameter = Parameter }];
        public Task<bool> InvokeActionAsync(PluginActionInvocation invocation)
        { Calls++; return Task.FromResult(true); }
    }

    [Fact]
    public async Task DispatchRequiresDeclaredActionAndBoundedArgument()
    {
        var fake = new Fake();
        Assert.False(await PluginActionDispatcher.InvokeAsync(fake, new("other", null, null)));
        Assert.False(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", new string('x', 4097), null)));
        Assert.Equal(0, fake.Calls);
        Assert.True(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", "sample", null)));
        Assert.Equal(1, fake.Calls);
    }

    [Fact]
    public void DuplicateAndInvalidDefinitionsAreRejected()
    {
        Assert.Throws<InvalidDataException>(() => PluginActionDispatcher.Validate([new("x", "A"), new("x", "B")]));
        Assert.Throws<InvalidDataException>(() => PluginActionDispatcher.Validate([new("", "A")]));
    }

    [Fact]
    public async Task TypedArgumentsRequireValidValuesBeforeCallingPlugin()
    {
        var fake = new Fake { Parameter = new(PluginActionParameterKind.Integer, Required: true, Minimum: 1, Maximum: 20) };
        foreach (var invalid in new string?[] { null, "", "0", "21", "1.5", " 3", "2147483648" })
            Assert.False(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", invalid, null)));
        Assert.Equal(0, fake.Calls);
        Assert.True(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", "3", null)));
        fake.Parameter = new(PluginActionParameterKind.Boolean);
        Assert.False(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", "TRUE", null)));
        Assert.True(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", "false", null)));
        Assert.True(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", null, null)));
        fake.Parameter = new(PluginActionParameterKind.Choice, Required: true, Choices: ["small", "large"]);
        Assert.False(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", "Small", null)));
        Assert.True(await PluginActionDispatcher.InvokeAsync(fake, new("allowed", "large", null)));
        Assert.Equal(4, fake.Calls);
    }

    [Fact]
    public void InvalidTypedDefinitionsAreRejected()
    {
        foreach (var p in new PluginActionParameter[] {
            new((PluginActionParameterKind)999),
            new(PluginActionParameterKind.Text, Minimum: 1),
            new(PluginActionParameterKind.Integer, Minimum: 2, Maximum: 1),
            new(PluginActionParameterKind.Choice, Choices: ["x", "x"]),
            new(PluginActionParameterKind.Choice, Choices: []),
            new(PluginActionParameterKind.Boolean, DefaultValue: "TRUE"),
            new(PluginActionParameterKind.Integer, Required: true, DefaultValue: "")
        })
            Assert.Throws<InvalidDataException>(() => PluginActionDispatcher.Validate([new("x", "A") { Parameter = p }]));
    }

    private sealed class ResultFake : IPluginActions, IPluginActionExecution
    {
        internal PluginActionExecutionKind Kind = PluginActionExecutionKind.Result;
        internal PluginActionOutcome Outcome = new(PluginActionCompletion.Completed);
        internal bool SawCancelableToken;
        public IReadOnlyList<PluginActionDefinition> GetActions() => [new("result", "Result") { ExecutionKind = Kind }];
        public Task<bool> InvokeActionAsync(PluginActionInvocation invocation) => Task.FromResult(true);
        public Task<PluginActionOutcome> ExecuteActionAsync(PluginActionInvocation invocation, CancellationToken cancellationToken)
        { SawCancelableToken = cancellationToken.CanBeCanceled; return Task.FromResult(Outcome); }
    }

    [Fact]
    public async Task StructuredActionValidationRejectsFalseCancellationAndUnboundedResult()
    {
        using var cts = new CancellationTokenSource();
        var plugin = new ResultFake { Outcome = new(PluginActionCompletion.Cancelled) };
        cts.Cancel();
        bool declared = true;
        var result = await PluginActionDispatcher.ExecuteAsync(plugin, new("result", null, null), cts.Token, b => declared = b);
        Assert.False(declared);
        Assert.False(plugin.SawCancelableToken);
        Assert.Equal(PluginActionCompletion.Failed, result.Completion);

        plugin.Kind = PluginActionExecutionKind.Cancellable;
        result = await PluginActionDispatcher.ExecuteAsync(plugin, new("result", null, null), cts.Token, b => declared = b);
        Assert.True(declared);
        Assert.True(plugin.SawCancelableToken);
        Assert.Equal(PluginActionCompletion.Cancelled, result.Completion);
        plugin.Outcome = new(PluginActionCompletion.Completed, new string('x', 513));
        Assert.Equal(PluginActionCompletion.Failed, (await PluginActionDispatcher.ExecuteAsync(plugin, new("result", null, null))).Completion);
        plugin.Outcome = new((PluginActionCompletion)999);
        Assert.Equal(PluginActionCompletion.Failed, (await PluginActionDispatcher.ExecuteAsync(plugin, new("result", null, null))).Completion);
    }
}
