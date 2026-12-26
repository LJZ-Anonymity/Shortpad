using System.IO;
using System.Security.Cryptography;
using Shortpad.Contracts.Plugins;
using Shortpad.Tests.PluginFixture;
using Xunit;

namespace Shortpad.Tests;

public sealed class VerifiedPluginImageTests
{
    [Fact]
    public void SnapshotRejectsReplacementAndUnknownDependencies()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "fixture.dll");
            byte[] original = File.ReadAllBytes(typeof(InertPlugin).Assembly.Location);
            File.WriteAllBytes(path, original);
            string hash = Convert.ToHexString(SHA256.HashData(original));
            Assert.Throws<InvalidDataException>(() => VerifiedPluginImage.Read(path, hash, _ => false));
            var image = VerifiedPluginImage.Read(path, hash, name =>
                name.Name is "System.Runtime" or "Shortpad.Contracts");
            Assert.Equal("com.shortpad.tests.verified", image.PluginId);
            File.WriteAllBytes(path, [1, 2, 3]);
            Assert.Throws<InvalidDataException>(() => VerifiedPluginImage.Read(path, hash, _ => true));
            using var stream = image.OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            Assert.Equal(original, copy.ToArray());
            Assert.False(stream.CanWrite);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void NativeImportsRequireExactSystemLibraryAndEntryPoint()
    {
        Assert.True(PluginSystemImports.IsAllowed("USER32.DLL", "GetForegroundWindow"));
        Assert.True(PluginSystemImports.IsAllowed("shell32.dll", "SHEmptyRecycleBin"));
        Assert.False(PluginSystemImports.IsAllowed("user32.dll", "OtherFunction"));
        Assert.False(PluginSystemImports.IsAllowed(@"C:\Windows\System32\user32.dll", "GetForegroundWindow"));
        Assert.False(PluginSystemImports.IsAllowed("custom.dll", "GetForegroundWindow"));
    }
}
