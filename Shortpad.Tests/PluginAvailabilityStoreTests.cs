using System.IO;
using Shortpad.Plugins;
using Shortpad.Helpers.Platform;
using Shortpad.Tests.PluginFixture;
using Xunit;

namespace Shortpad.Tests;

public sealed class PluginAvailabilityStoreTests
{
    [Fact]
    public void InspectReadsFixtureWithoutRegisteringAnActiveHost()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        string root = AppPathHelper.PluginFolder;
        string path = Path.Combine(root, "inspect-test-" + Guid.NewGuid().ToString("N") + ".dll");
        Directory.CreateDirectory(root);
        File.WriteAllBytes(path, File.ReadAllBytes(typeof(InertPlugin).Assembly.Location));
        try
        {
            var loader = new ModuleLoader();
            var metadata = loader.InspectPluginFile(path);
            Assert.Equal("com.shortpad.tests.verified", metadata.Id);
            Assert.Empty(loader.GetAllCachedMetadata());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void DisabledFilesPersistAndDoNotAffectOtherPlugins()
    {
        string temp = Path.Combine(Path.GetTempPath(), "shortpad-plugin-test-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(temp, "Plugins");
        string settings = Path.Combine(temp, "settings", "disabled.json");
        try
        {
            var store = new PluginAvailabilityStore(root, settings);
            string first = Path.Combine(root, "First.dll");
            string second = Path.Combine(root, "Second.dll");
            Assert.True(store.IsEnabled(first));
            store.SetEnabled(first, false);
            var reopened = new PluginAvailabilityStore(root, settings);
            Assert.False(reopened.IsEnabled(first.ToUpperInvariant()));
            Assert.True(reopened.IsEnabled(second));
            reopened.SetEnabled(first, true);
            Assert.True(store.IsEnabled(first));
            Assert.Throws<ArgumentException>(() => store.IsEnabled(Path.Combine(temp, "Outside.dll")));
        }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }
}
