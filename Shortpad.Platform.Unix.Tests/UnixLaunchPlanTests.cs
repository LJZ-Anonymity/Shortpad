using Shortpad.Contracts.Launching;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class UnixLaunchPlanTests
{
    private static System.Diagnostics.ProcessStartInfo Plan(LaunchRequest request, UnixDesktop desktop = UnixDesktop.Linux) =>
        UnixLaunchPlan.Create(request, desktop, p => p is "/opt/app" or "/opt/browser",
            p => p is "/opt/app" or "/home/user/a b.txt", p => p == "/home/user/folder",
            p => p == "xdg-open" ? "/usr/bin/xdg-open" : null);

    [Theory]
    [InlineData(false, "/usr/bin/xdg-open")]
    [InlineData(true, "/usr/bin/open")]
    public void OpensAssociatedTargetsWithoutShell(bool mac, string opener)
    {
        var desktop = mac ? UnixDesktop.MacOS : UnixDesktop.Linux;
        var url = Plan(new() { Kind = LaunchKind.OpenWebsite, Location = "https://example.com/a?x=1&y=2" }, desktop);
        Assert.Equal(opener, url.FileName);
        Assert.False(url.UseShellExecute);
        Assert.Equal("https://example.com/a?x=1&y=2", Assert.Single(url.ArgumentList));
        var file = Plan(new() { Kind = LaunchKind.OpenFile, Location = "/home/user/a b.txt", LiteralLocation = true }, desktop);
        Assert.Equal("/home/user/a b.txt", Assert.Single(file.ArgumentList));
    }

    [Fact]
    public void ExecutablePreservesArgumentsAndWorkingDirectory()
    {
        var info = Plan(new() { Kind = LaunchKind.OpenFile, Location = "/opt/app", Arguments = "--name \"a b\"", WorkingDirectory = "/tmp" });
        Assert.Equal("/opt/app", info.FileName);
        Assert.Equal("--name \"a b\"", info.Arguments);
        Assert.Equal("/tmp", info.WorkingDirectory);
    }

    [Fact]
    public void CustomBrowserReceivesOneArgument()
    {
        var info = Plan(new() { Kind = LaunchKind.OpenWebsite, Location = "https://example.com", WebsiteMode = 8, BrowserPath = "/opt/browser" });
        Assert.Equal("/opt/browser", info.FileName);
        Assert.Equal("https://example.com", Assert.Single(info.ArgumentList));
    }

    [Fact]
    public void DesktopEntryUsesGioWithoutReconstructingArguments()
    {
        string path = Path.GetFullPath("应用目录/My Editor.desktop");
        var request = new LaunchRequest { Kind = LaunchKind.OpenDesktopEntry, Location = path };
        var info = UnixLaunchPlan.Create(request, UnixDesktop.Linux, _ => false, p => p == path,
            _ => false, p => p == "gio" ? "/usr/bin/gio" : null);
        Assert.Equal("/usr/bin/gio", info.FileName);
        Assert.False(info.UseShellExecute);
        Assert.Equal(new[] { "launch", path }, info.ArgumentList);
        Assert.Throws<NotSupportedException>(() => UnixLaunchPlan.Create(request, UnixDesktop.MacOS,
            _ => false, _ => true, _ => false, _ => "/usr/bin/gio"));
        Assert.Throws<NotSupportedException>(() => UnixLaunchPlan.Create(request, UnixDesktop.Linux,
            _ => false, _ => true, _ => false, _ => null));
        Assert.Throws<NotSupportedException>(() => UnixLaunchPlan.Create(request with { Arguments = "--extra" },
            UnixDesktop.Linux, _ => false, _ => true, _ => false, _ => "/usr/bin/gio"));
        Assert.Throws<NotSupportedException>(() => UnixLaunchPlan.Create(request with { WindowStyle = WindowShowStyle.Maximized },
            UnixDesktop.Linux, _ => false, _ => true, _ => false, _ => "/usr/bin/gio"));
    }

    [Fact]
    public void RejectsUnsupportedOrInvalidRequests()
    {
        Assert.Throws<NotSupportedException>(() => Plan(new() { Kind = LaunchKind.OpenFile, Location = "/opt/app", RunAsAdmin = true }));
        Assert.Throws<NotSupportedException>(() => Plan(new() { Kind = LaunchKind.OpenUwpApp, Location = "app" }));
        Assert.Throws<NotSupportedException>(() => Plan(new() { Kind = LaunchKind.OpenFile, Location = "/opt/app", WindowStyle = WindowShowStyle.Maximized }));
        Assert.Throws<NotSupportedException>(() => Plan(new() { Kind = LaunchKind.OpenWebsite, Location = "https://example.com", WebsiteMode = 2 }));
        Assert.Throws<ArgumentException>(() => Plan(new() { Kind = LaunchKind.OpenUri, Location = "--bad" }));
        Assert.Throws<NotSupportedException>(() => Plan(new() { Kind = LaunchKind.OpenFile, Location = "/home/user/a b.txt", Arguments = "--x" }));
    }
}
