using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class LinuxAutoStartStoreTests
{
    [Fact]
    public void WritesReadsAndRemovesOnlyManagedEntry()
    {
        string root = Path.Combine(Path.GetTempPath(), "shortpad-autostart-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new LinuxAutoStartStore(root);
            string path = Path.Combine(root, "程序 $100%", "Shortpad");
            string command = $"\"{path}\" -autorun";
            Assert.Equal((null, null), store.Read());
            store.Write(command);
            Assert.Equal((command, false), store.Read());
            string file = Path.Combine(root, "autostart", "io.github.ljz-anonymity.shortpad.desktop");
            string content = File.ReadAllText(file);
            Assert.Contains("\\\\$100%%", content);
            File.WriteAllText(file, content.Replace("Hidden=false", "Hidden=true"));
            Assert.Equal((command, true), store.Read());
            Assert.Throws<IOException>(() => store.Write(command));
            store.Write(null);
            Assert.Equal((null, null), store.Read());
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void NeverOverwritesForeignOrEditedFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), "shortpad-autostart-" + Guid.NewGuid().ToString("N"));
        try
        {
            string folder = Path.Combine(root, "autostart");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "io.github.ljz-anonymity.shortpad.desktop");
            const string original = "[Desktop Entry]\nExec=other\n";
            File.WriteAllText(file, original);
            var store = new LinuxAutoStartStore(root);
            Assert.Throws<IOException>(() => store.Read());
            Assert.Throws<IOException>(() => store.Write(null));
            Assert.Throws<IOException>(() => store.Write($"\"{Path.Combine(root, "Shortpad")}\" -autorun"));
            Assert.Equal(original, File.ReadAllText(file));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
