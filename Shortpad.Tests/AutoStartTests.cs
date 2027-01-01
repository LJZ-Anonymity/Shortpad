using Shortpad.Helpers.Platform;
using Shortpad.Platform.Startup;
using Shortpad.Services.Files;
using Xunit;

namespace Shortpad.Tests;

public sealed class AutoStartTests
{
    private const string Exe = @"C:\Apps\Shortpad.exe";
    private sealed class Store : IAutoStartStore
    {
        public string? Command;
        public bool? Disabled;
        public bool FailRead;
        public int Writes;
        public (string?, bool?) Read() => FailRead ? throw new UnauthorizedAccessException() : (Command, Disabled);
        public void Write(string? command) { Command = command; Writes++; }
    }

    [Fact]
    public void Inspection_IsReadOnlyAndDistinguishesStaleDisabledAndConflict()
    {
        var store = new Store();
        Assert.Equal(AutoStartKind.Missing, AutoStartHelper.Inspect(Exe, store, _ => true).Kind);
        store.Command = AutoStartHelper.BuildStartupCommand(Exe);
        Assert.Equal(AutoStartKind.Current, AutoStartHelper.Inspect(Exe, store, _ => true).Kind);
        store.Disabled = true;
        Assert.True(AutoStartHelper.Inspect(Exe, store, _ => true).WindowsDisabled);
        Assert.False(AutoStartHelper.TrySet(true, Exe, out _, out _, store, _ => true));
        store.Command = @"""D:\Old Path\Shortpad.exe"" -autorun";
        Assert.Equal(AutoStartKind.Stale, AutoStartHelper.Inspect(Exe, store, _ => true).Kind);
        store.Command = @"""C:\Other.exe"" -autorun";
        Assert.Equal(AutoStartKind.Conflict, AutoStartHelper.Inspect(Exe, store, _ => true).Kind);
        store.FailRead = true;
        Assert.Equal(AutoStartKind.Unreadable, AutoStartHelper.Inspect(Exe, store, _ => true).Kind);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public void ExplicitRepair_CanRollBackToPreviousCommand()
    {
        var store = new Store { Command = @"""D:\Old Path\Shortpad.exe"" -autorun" };
        string? previous = store.Command;
        Assert.True(AutoStartHelper.TrySet(true, Exe, out _, out var rollback, store, _ => true));
        Assert.Equal(AutoStartHelper.BuildStartupCommand(Exe), store.Command);
        rollback!();
        Assert.Equal(previous, store.Command);
        Assert.False(AutoStartHelper.TrySet(true, @"C:\Missing\Shortpad.exe", out _, out _, store, _ => false));
    }
}
