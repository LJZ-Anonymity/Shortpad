using Shortpad.Contracts.Models;
using Shortpad.Managers;
using Xunit;

namespace Shortpad.Tests;

public sealed class FileTargetsTests
{
    [Fact]
    public void TargetList_RoundTripsPathsArgumentsAndOrder()
    {
        FileTarget[] targets = [new(@"C:\a;b\app.exe", "--name \"A B\"", @"C:\work dir"), new(@"D:\文档\file.txt")];
        Assert.Equal(targets, FileTargets.Decode(FileTargets.Encode(targets)));
        Assert.Equal(@"C:\plain.txt", FileTargets.Encode([new(@"C:\plain.txt")]));
        Assert.Equal(new FileTarget(@"C:\plain.txt"), Assert.Single(FileTargets.Decode(@"C:\plain.txt")));
        Assert.Throws<ArgumentException>(() => FileTargets.Encode([new("")]));
    }

    [Fact]
    public void ActionTypeValues_RemainStableAndOldMultipleTypeIsNotReused()
    {
        Assert.Equal(0, (int)ActionType.OpenFile);
        Assert.Equal(3, (int)ActionType.OpenUwpApp);
        Assert.Equal(4, (int)ActionType.OpenUri);
        Assert.Equal(5, (int)ActionType.LoadPlugin);
        Assert.Equal(6, (int)ActionType.OpenActionPage);
        Assert.Equal(7, (int)ActionType.ExecuteCommand);
        Assert.False(ActionTypeNames.TryParse("2", out _));
        Assert.False(ActionTypeNames.TryParse("OpenFiles", out _));
    }

    [Fact]
    public void Mcp_DoesNotGrantMultipleTargetsOrExplicitLaunchOptionsByDefault()
    {
        var action = new ButtonData { ActionType = ActionType.OpenFile, Location = @"C:\a.txt" };
        Assert.True(McpActionService.IsFileTargetAllowed(action));
        action.Location = FileTargets.Encode([new(@"C:\a.txt"), new(@"C:\b.txt")]);
        Assert.False(McpActionService.IsFileTargetAllowed(action));
        action.Location = FileTargets.Encode([new(@"C:\a.exe", "--test")]);
        Assert.False(McpActionService.IsFileTargetAllowed(action));
    }
}
