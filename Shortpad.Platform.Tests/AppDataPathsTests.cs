using Shortpad.Platform.Storage;
using Xunit;

namespace Shortpad.Platform.Tests;

public sealed class AppDataPathsTests
{
    [Theory]
    [InlineData("# comment\n\npath=relative/data", "relative/data")]
    [InlineData("// comment\nPATH = /data", "/data")]
    [InlineData("  relative/data  ", "relative/data")]
    [InlineData("path=  ", null)]
    [InlineData("# comment\n// comment", null)]
    public void ReadsExistingConfigurationFormats(string config, string? expected)
    {
        Assert.Equal(expected, AppDataPaths.ReadConfiguredRoot(config.Split('\n')));
    }

    [Fact]
    public void ResolvesRelativeRootsAgainstProgramDirectory()
    {
        string program = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "shortpad-program"));
        string root = AppDataPaths.ResolveRoot(program, " data ");
        Assert.Equal(Path.Combine(program, "data"), root);
        Assert.Equal(root, AppDataPaths.ResolveRoot("unused", root));
        Assert.Equal(Path.Combine(root, "PluginData"), new AppDataPaths(root).PluginData);
        Assert.Equal(Path.Combine(program, "Plugins"), AppDataPaths.PluginDirectory(program));
    }

    [Fact]
    public void RejectsEmptyRoot() => Assert.Throws<ArgumentException>(() => AppDataPaths.ResolveRoot("unused", " "));
}
