using Shortpad.Contracts.Constants;
using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public sealed class PluginDataDirectoryTests
{
    [Fact]
    public void PreservesFilesystemRoot()
    {
        string root = Path.GetPathRoot(Path.GetFullPath(Path.GetTempPath()))!;
        Assert.Equal(Path.Combine(root, "com.shortpad.test"),
            HostProtocol.GetPluginDataDirectory(root, "com.shortpad.test"));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    public void RejectsInvalidPluginIds(string id)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            HostProtocol.GetPluginDataDirectory(Path.GetTempPath(), id));
    }

    [Fact]
    public void RejectsRelativeRoot()
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            HostProtocol.GetPluginDataDirectory("relative", "com.shortpad.test"));
    }
}
