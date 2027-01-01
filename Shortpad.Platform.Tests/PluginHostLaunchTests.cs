using Shortpad.Platform.Plugins;
using Xunit;

namespace Shortpad.Platform.Tests;

public sealed class PluginHostLaunchTests
{
    [Fact]
    public void PreservesArgumentBoundariesAndVerification()
    {
        string host = Path.Combine(Path.GetTempPath(), "host dir", "host");
        string hash = new('a', 64);
        var start = PluginHostLaunch.CreateStartInfo(host, "插件 文件.dll", "pipe", "root dir", "data dir", hash, "test.plugin");
        Assert.False(start.UseShellExecute);
        Assert.Equal(host, start.FileName);
        Assert.Equal(new[] { "插件 文件.dll", "pipe", "root dir", "data dir", "--verified-sha256", hash, "test.plugin" }, start.ArgumentList);
    }

    [Fact]
    public void RejectsIncompleteVerification()
    {
        Assert.Throws<ArgumentException>(() => PluginHostLaunch.CreateStartInfo("host", "module", "pipe", "root", "data", new string('a', 64)));
        Assert.Throws<ArgumentException>(() => PluginHostLaunch.CreateStartInfo("host", "module", "pipe", "root", "data", "bad", "test.plugin"));
        Assert.Throws<ArgumentException>(() => PluginHostLaunch.CreateStartInfo("host", "module", "pipe", "root", "data", null, "test.plugin"));
        Assert.Equal(4, PluginHostLaunch.CreateStartInfo("host", "module", "pipe", "root", "data").ArgumentList.Count);
    }

    [Fact]
    public void PortableNamesAreShortAndDistinct()
    {
        string first = PluginHostLaunch.CreatePortablePipeName();
        string second = PluginHostLaunch.CreatePortablePipeName();
        Assert.Equal(25, first.Length);
        Assert.Matches("^sp-[A-Za-z0-9_-]{22}$", first);
        Assert.NotEqual(first, second);
    }
}
