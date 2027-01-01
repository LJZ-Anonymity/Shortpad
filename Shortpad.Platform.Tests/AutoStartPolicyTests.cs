using Shortpad.Platform.Startup;
using Xunit;

namespace Shortpad.Platform.Tests;

public sealed class AutoStartPolicyTests
{
    private sealed class Store : IAutoStartStore
    {
        public string? Command;
        public bool? Disabled;
        public bool FailVerification;
        public int Writes;
        public (string?, bool?) Read() => (FailVerification && Writes == 1 ? "unexpected" : Command, Disabled);
        public void Write(string? command) { Command = command; Writes++; }
    }

    private static string Current => Path.Combine(Path.GetTempPath(), "Shortpad");
    private static bool Owned(string path) => Path.GetFileName(path) == "Shortpad";

    [Fact]
    public void InspectsAndRestoresWithoutDependingOnWindows()
    {
        var store = new Store();
        Assert.Equal(AutoStartRegistrationKind.Missing, AutoStartPolicy.Inspect(store, Current, Owned, StringComparison.Ordinal).Kind);
        var rollback = AutoStartPolicy.Apply(store, true, Current, Owned, StringComparison.Ordinal, AutoStartCommand.Format, "disabled", _ => true);
        Assert.Equal(AutoStartRegistrationKind.Current, AutoStartPolicy.Inspect(store, Current, Owned, StringComparison.Ordinal, _ => true).Kind);
        rollback();
        Assert.Null(store.Command);
    }

    [Fact]
    public void RejectsDisabledAndForeignEntriesWithoutWriting()
    {
        var store = new Store { Disabled = true };
        Assert.Throws<InvalidOperationException>(() => AutoStartPolicy.Apply(store, true, Current, Owned,
            StringComparison.Ordinal, AutoStartCommand.Format, "disabled", _ => true));
        store.Disabled = false;
        store.Command = AutoStartCommand.Format(Path.Combine(Path.GetTempPath(), "Other"));
        Assert.Throws<InvalidOperationException>(() => AutoStartPolicy.Apply(store, false, Current, Owned,
            StringComparison.Ordinal, AutoStartCommand.Format, "disabled", _ => true));
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public void RollsBackFailedWriteVerification()
    {
        var store = new Store { FailVerification = true };
        Assert.Throws<IOException>(() => AutoStartPolicy.Apply(store, true, Current, Owned,
            StringComparison.Ordinal, AutoStartCommand.Format, "disabled", _ => true));
        Assert.Null(store.Command);
        Assert.Equal(2, store.Writes);
    }

    [Fact]
    public void RollbackDoesNotOverwriteLaterChanges()
    {
        var store = new Store();
        var rollback = AutoStartPolicy.Apply(store, true, Current, Owned, StringComparison.Ordinal, AutoStartCommand.Format, "disabled", _ => true);
        store.Command = "changed externally";
        Assert.Throws<IOException>(rollback);
        Assert.Equal("changed externally", store.Command);
    }
}
