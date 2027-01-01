using System.Security.Cryptography;
using Shortpad.Contracts.Constants;
using Shortpad.PluginHost.Core;
using Shortpad.Tests.PluginFixture;
using Xunit;

namespace Shortpad.PluginHost.Core.Tests;

public class VerifiedPluginLoaderTests
{
    [Fact]
    public void LoadsOnlyMatchingVerifiedFixture()
    {
        string path = typeof(InertPlugin).Assembly.Location;
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        var context = new VerifiedManagedPluginLoadContext([Path.GetDirectoryName(typeof(object).Assembly.Location)!]);
        try
        {
            var module = VerifiedPluginLoader.Load(path, Path.GetDirectoryName(path)!, hash, "com.shortpad.tests.verified", context);
            Assert.Equal("com.shortpad.tests.verified", module.Id);
            Assert.True(module.MinHostApiVersion <= HostProtocol.Version);
        }
        finally { context.Unload(); }
    }

    [Fact]
    public void RejectsWrongIdentityAndFingerprintBeforeInstantiation()
    {
        string path = typeof(InertPlugin).Assembly.Location;
        string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        var context = new VerifiedManagedPluginLoadContext([Path.GetDirectoryName(typeof(object).Assembly.Location)!]);
        try
        {
            var mismatch = Assert.Throws<VerifiedPluginLoadException>(() =>
                VerifiedPluginLoader.Load(path, Path.GetDirectoryName(path)!, hash, "com.shortpad.other", context));
            Assert.Equal("ERR_LOAD_FAILED", mismatch.Code);
            Assert.Throws<InvalidDataException>(() =>
                VerifiedPluginLoader.Load(path, Path.GetDirectoryName(path)!, new string('0', 64), "com.shortpad.tests.verified", context));
            var invalid = Assert.Throws<VerifiedPluginLoadException>(() =>
                VerifiedPluginLoader.Load(path, Path.GetDirectoryName(path)!, hash, "../bad", context));
            Assert.Equal(HostProtocol.ErrorInvalidPluginId, invalid.Code);
            var outside = Assert.Throws<VerifiedPluginLoadException>(() =>
                VerifiedPluginLoader.Load(path, Path.Combine(Path.GetDirectoryName(path)!, "child"), hash, "com.shortpad.tests.verified", context));
            Assert.Equal("ERR_PATH_OUTSIDE_ROOT", outside.Code);
        }
        finally { context.Unload(); }
    }
}
