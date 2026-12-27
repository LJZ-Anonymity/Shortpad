using Shortpad.Platform.Launching;
using Shortpad.Contracts.Models;
using Shortpad.Managers;
using Xunit;

namespace Shortpad.Tests;

public sealed class CommandActionTests
{
    [Theory]
    [InlineData("echo hello", true)]
    [InlineData("powershell -Command \"Get-Date\"", true)]
    [InlineData("", false)]
    [InlineData("echo a\necho b", false)]
    [InlineData("echo\0hello", false)]
    public void ValidatesSingleLineCommand(string command, bool expected) =>
        Assert.Equal(expected, TerminalCommand.IsValid(command));

    [Fact]
    public void WindowsUsesNativeConsoleAndOptionalUac()
    {
        var normal = TerminalCommand.CreateWindows("echo hello", false, "system");
        var elevated = TerminalCommand.CreateWindows("echo hello", true, "system");
        Assert.True(normal.UseShellExecute);
        Assert.Contains("cmd.exe", normal.FileName);
        Assert.Contains("pause", normal.Arguments);
        Assert.Equal("runas", elevated.Verb);
        Assert.False(elevated.RedirectStandardOutput);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LinuxPassesCommandAsSeparateArgument(bool admin)
    {
        const string command = "echo \"a'b\"";
        var info = TerminalCommand.CreateLinux(command, admin, "/usr/bin/gnome-terminal", true);
        Assert.Equal(command, info.ArgumentList[^1]);
        Assert.Equal("--", info.ArgumentList[0]);
        Assert.Equal(admin, info.ArgumentList[3].Contains("sudo"));
    }

    [Fact]
    public void MacUsesTerminalAndQuotesCommand()
    {
        var info = TerminalCommand.CreateMacOS("echo 'hello'", true);
        Assert.Equal("/usr/bin/osascript", info.FileName);
        Assert.Contains("sudo", info.ArgumentList[2]);
        Assert.Contains("'\\''", info.ArgumentList[2]);
    }

    [Fact]
    public void CommandIsNotAvailableToMcp() =>
        Assert.True(McpActionService.IsBlockedActionType(ActionType.ExecuteCommand));
}