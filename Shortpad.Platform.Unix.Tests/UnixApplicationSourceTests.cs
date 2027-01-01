using Xunit;
using Shortpad.Contracts.Launching;

namespace Shortpad.Platform.Unix.Tests;

public sealed class UnixApplicationSourceTests
{
    [Fact]
    public void ReadsLocalizedNameAndOptionalFilePlaceholder()
    {
        var result = DesktopEntryParser.Parse("""
            [Desktop Entry]
            Type=Application
            Name=Editor
            Name[zh_CN]=编辑器
            Exec="/opt/My Editor" %F
            [Desktop Action Other]
            Name=Other
            Exec=other
            """, "zh-CN", name => name == "/opt/My Editor" ? name : null);
        Assert.Equal("编辑器", result);
    }

    [Theory]
    [InlineData("Hidden=true")]
    [InlineData("NoDisplay=true")]
    [InlineData("TryExec=missing")]
    public void IgnoresHiddenOrUnusableEntries(string setting)
    {
        Assert.Null(DesktopEntryParser.Parse($"[Desktop Entry]\nType=Application\nName=App\nExec=app\n{setting}",
            null, name => name == "app" ? name : null));
    }

    [Fact]
    public void KeepsDesktopEntriesWithArgumentsAndTerminalRequirements()
    {
        Assert.Equal("App", DesktopEntryParser.Parse("[Desktop Entry]\nType=Application\nName=App\nExec=app --private\nTerminal=true", null, n => n));
        Assert.Equal("App", DesktopEntryParser.Parse("[Desktop Entry]\nType=Application\nName=App\nDBusActivatable=true", null, n => n));
        Assert.Null(DesktopEntryParser.Parse("[Desktop Entry]\nType=Application\nName=App", null, n => n));
    }

    [Fact]
    public void RespectsDesktopVisibility()
    {
        const string entry = "[Desktop Entry]\nType=Application\nName=App\nExec=app\n";
        var desktops = new HashSet<string>(StringComparer.Ordinal) { "GNOME" };
        Assert.NotNull(DesktopEntryParser.Parse(entry + "OnlyShowIn=GNOME;", null, n => n, desktops));
        Assert.Null(DesktopEntryParser.Parse(entry + "OnlyShowIn=KDE;", null, n => n, desktops));
        Assert.Null(DesktopEntryParser.Parse(entry + "NotShowIn=GNOME;", null, n => n, desktops));
    }

    [Fact]
    public void UserOverrideCanHideSystemEntry()
    {
        string root = Path.Combine(Path.GetTempPath(), "shortpad-desktop-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string user = Path.Combine(root, "user"), system = Path.Combine(root, "system");
            Directory.CreateDirectory(Path.Combine(user, "applications"));
            Directory.CreateDirectory(Path.Combine(system, "applications"));
            File.WriteAllText(Path.Combine(user, "applications", "editor.desktop"), "[Desktop Entry]\nHidden=true");
            File.WriteAllText(Path.Combine(system, "applications", "editor.desktop"), "[Desktop Entry]\nType=Application\nName=Editor\nExec=editor");
            File.WriteAllText(Path.Combine(system, "applications", "other.desktop"), "[Desktop Entry]\nType=Application\nName=Other\nExec=other");
            var apps = UnixApplicationSource.ReadDesktopEntries([user, system], "en", n => n).ToArray();
            var app = Assert.Single(apps);
            Assert.Equal("Other", app.Name);
            Assert.Equal(LaunchKind.OpenDesktopEntry, app.CreateLaunchRequest().Kind);
            Assert.Equal(Path.Combine(system, "applications", "other.desktop"), app.CreateLaunchRequest().Location);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void MacDiscoveryFindsBundlesWithoutEnteringThem()
    {
        string root = Path.Combine(Path.GetTempPath(), "shortpad-app-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            string apps = Path.Combine(root, "Applications");
            Directory.CreateDirectory(Path.Combine(apps, "Editor.app", "Contents", "Nested.app"));
            Directory.CreateDirectory(Path.Combine(apps, "Utilities", "Terminal.app"));
            var found = UnixApplicationSource.ReadMacApplications([apps]).Select(a => a.Name).Order().ToArray();
            Assert.Equal(new[] { "Editor", "Terminal" }, found);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public async Task LinuxDesktopEntryLaunchesThroughSystemGio()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/gio")) return;
        string root = Path.Combine(Path.GetTempPath(), "shortpad-desktop-launch-" + Guid.NewGuid().ToString("N"));
        try
        {
            string directory = Path.Combine(root, "applications");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "测试 Editor.desktop"),
                "[Desktop Entry]\nType=Application\nName=测试编辑器\nExec=/bin/true --example %f\n");
            var app = Assert.Single(UnixApplicationSource.ReadDesktopEntries([root], "zh-CN", n => n));
            var result = await new UnixActionLauncher().LaunchAsync(app.CreateLaunchRequest());
            Assert.True(result.Success, result.ErrorMessage);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
