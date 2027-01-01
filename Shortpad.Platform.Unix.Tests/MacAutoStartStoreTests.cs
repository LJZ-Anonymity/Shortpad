using Shortpad.Platform.Startup;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class MacAutoStartStoreTests
{
    [Theory]
    [InlineData("disabled services = {\n \"io.github.ljz-anonymity.shortpad\" => disabled\n}", true)]
    [InlineData("disabled services = {\n \"io.github.ljz-anonymity.shortpad\" => true\n}", true)]
    [InlineData("disabled services = {\n \"io.github.ljz-anonymity.shortpad\" => enabled\n}", false)]
    [InlineData("disabled services = {\n \"other\" => disabled\n}", false)]
    [InlineData("unexpected output", null)]
    [InlineData("disabled services = {\n \"io.github.ljz-anonymity.shortpad\" => unknown\n}", null)]
    [InlineData("disabled services = {\n io.github.ljz-anonymity.shortpad => disabled\n}", null)]
    [InlineData("disabled services = {\n \"io.github.ljz-anonymity.shortpad\" => enabled\n \"io.github.ljz-anonymity.shortpad\" => disabled\n}", null)]
    public void ReadsOnlyRecognizedLaunchdState(string output, bool? expected) =>
        Assert.Equal(expected, MacLaunchAgentStatus.ParseDisabled(output));

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void DoesNotEnableWhenLaunchdStateIsDisabledOrUnknown(bool? disabled)
    {
        string root = Path.Combine(Path.GetTempPath(), "shortpad-launchagent-" + Guid.NewGuid().ToString("N"));
        var store = new MacAutoStartStore(root, () => disabled);
        Assert.Equal((null, disabled), store.Read());
        Assert.Throws<IOException>(() => store.Write(AutoStartCommand.Format(Path.Combine(root, "Shortpad"))));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void WritesReadsAndRemovesManagedPlist()
    {
        string root = Path.Combine(Path.GetTempPath(), "shortpad-launchagent-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new MacAutoStartStore(root);
            string path = Path.Combine(root, "应用 & Tools", "Shortpad");
            string command = AutoStartCommand.Format(path);
            Assert.Equal((null, null), store.Read());
            store.Write(command);
            Assert.Equal((command, null), store.Read());
            string file = Path.Combine(root, "io.github.ljz-anonymity.shortpad.plist");
            Assert.Contains("&amp;", File.ReadAllText(file));
            store.Write(null);
            Assert.Equal((null, null), store.Read());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void RejectsForeignAndModifiedPlists()
    {
        string root = Path.Combine(Path.GetTempPath(), "shortpad-launchagent-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            string file = Path.Combine(root, "io.github.ljz-anonymity.shortpad.plist");
            const string original = "<plist><dict><key>Label</key><string>other</string></dict></plist>";
            File.WriteAllText(file, original);
            var store = new MacAutoStartStore(root);
            Assert.Throws<IOException>(() => store.Read());
            Assert.Throws<IOException>(() => store.Write(null));
            Assert.Throws<IOException>(() => store.Write(AutoStartCommand.Format(Path.Combine(root, "Shortpad"))));
            Assert.Equal(original, File.ReadAllText(file));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
