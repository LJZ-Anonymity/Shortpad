using System.IO;
using Shortpad.Contracts.Plugins;
using Xunit;

namespace Shortpad.Tests;

public sealed class PluginActionDispatchTests
{
    private sealed class Fake : IPluginActions
    {
        public int Calls;
        public IReadOnlyList<PluginActionDefinition> GetActions() => [new("allowed", "Allowed")];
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
}
