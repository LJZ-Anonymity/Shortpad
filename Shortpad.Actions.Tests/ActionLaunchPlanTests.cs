using Shortpad.Actions;
using Shortpad.Contracts.Launching;
using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Actions.Tests;

public class ActionLaunchPlanTests
{
    [Fact]
    public void MapsWebsiteAndFileOptionsWithoutChangingStoredValues()
    {
        var data = new ButtonData { Location = "https://example.com", Data1 = "8", Data2 = "browser", Data3 = "2" };
        var website = ActionLaunchPlan.Create(data, LaunchKind.OpenWebsite);
        Assert.Equal(8, website.WebsiteMode);
        Assert.Equal("browser", website.BrowserPath);
        Assert.Equal((WindowShowStyle)2, website.WindowStyle);
        Assert.False(website.RunAsAdmin);

        data.Data1 = "True";
        data.Data2 = "true";
        var file = ActionLaunchPlan.Create(data, LaunchKind.OpenFile);
        Assert.True(file.RunAsAdmin);
        Assert.True(file.TryActivateExistingWindow);
        Assert.Null(file.BrowserPath);
    }

    [Fact]
    public void PreservesTargetOrderAndPerTargetOptions()
    {
        FileTarget[] targets = [new("first.exe", "--one", "work"), new("second.exe")];
        var decoded = ActionLaunchPlan.ReadFileTargets(FileTargets.Encode(targets));
        Assert.Equal(targets, decoded);
        var request = ActionLaunchPlan.ForTarget(new LaunchRequest { Kind = LaunchKind.OpenFile }, decoded[0], true);
        Assert.Equal("first.exe", request.Location);
        Assert.Equal("--one", request.Arguments);
        Assert.Equal("work", request.WorkingDirectory);
        Assert.True(request.LiteralLocation);
    }

    [Fact]
    public void RejectsEmptyOrMalformedTargets()
    {
        Assert.Throws<FormatException>(() => ActionLaunchPlan.ReadFileTargets(null));
        Assert.Throws<FormatException>(() => ActionLaunchPlan.ReadFileTargets("shortpad-targets:v1:{"));
    }
}
