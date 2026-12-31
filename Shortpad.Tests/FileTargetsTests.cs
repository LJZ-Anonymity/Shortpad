using Shortpad.Contracts.Models;
using Shortpad.Managers;
using Xunit;
using System.IO;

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
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, "test");
        try
        {
            var action = new ButtonData { ActionType = ActionType.OpenFile, Location = path };
            Assert.True(McpActionService.IsFileTargetAllowed(action));
            action.Location = FileTargets.Encode([new(path), new(path)]);
            Assert.False(McpActionService.IsFileTargetAllowed(action));
            action.Location = FileTargets.Encode([new(path, "--test")]);
            Assert.False(McpActionService.IsFileTargetAllowed(action));
            action.Location = path + " --test";
            Assert.False(McpActionService.IsFileTargetAllowed(action));
            action.Location = path;
            action.Data1 = "True";
            Assert.False(McpActionService.IsFileTargetAllowed(action));
            action.ActionType = ActionType.OpenWebsite;
            action.Data1 = "8";
            action.Location = "https://example.com";
            Assert.False(McpActionService.IsFileTargetAllowed(action));
            action.Data1 = "0";
            Assert.True(McpActionService.IsFileTargetAllowed(action));
        }
        finally { File.Delete(path); }
    }
}
