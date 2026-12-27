using Shortpad.Contracts.Plugins;
using Shortpad.Tests.PluginFixture;
using Xunit;

namespace Shortpad.Tests;

public class PluginManifestTests
{
    [Fact]
    public void ReadsAssemblyManifestWithoutInstantiatingPlugin()
    {
        var manifest = PluginManifestReader.Read(typeof(InertPlugin).Assembly.Location);
        Assert.NotNull(manifest);
        Assert.Equal("com.shortpad.tests.verified", manifest.Id);
        Assert.Equal("Verified fixture", manifest.Name);
        Assert.Equal("1.0", manifest.Version);
        Assert.Equal(5, manifest.MinHostApiVersion);
    }

    [Fact]
    public void AssemblyWithoutManifestReturnsNull()
    {
        Assert.Null(PluginManifestReader.Read(typeof(PluginManifestTests).Assembly.Location));
    }
}
