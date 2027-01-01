using Shortpad.Platform.Processes;
using Shortpad.Platform.Windows;
using Xunit;

namespace Shortpad.Tests;

public sealed class ProcessIdentityTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("  APP.EXE  ", "app")]
    [InlineData(@"C:\Apps\Demo.exe", "demo")]
    [InlineData(@"""C:\Program Files\Demo.exe""", "demo")]
    public void NormalizePreservesBlacklistNames(string input, string expected) =>
        Assert.Equal(expected, ProcessNameNormalizer.Normalize(input));

    [Fact]
    public void CurrentProcessCanBeIdentifiedWithoutAWindow()
    {
        var identity = WindowsProcessIdentity.FromProcessId((uint)Environment.ProcessId);
        Assert.False(identity.IsUnknown);
        Assert.True(identity.HasPath);
        Assert.Equal(ProcessNameNormalizer.Normalize(identity.ExePath), identity.Name);
    }

    [Fact]
    public void MissingProcessIdIsUnknown() =>
        Assert.True(WindowsProcessIdentity.FromProcessId(0).IsUnknown);
}
