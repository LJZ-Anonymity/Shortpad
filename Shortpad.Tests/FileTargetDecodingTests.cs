using Shortpad.Contracts.Models;
using Xunit;

namespace Shortpad.Tests;

public sealed class FileTargetDecodingTests
{
    [Theory]
    [InlineData("shortpad-targets:v1:{")]
    [InlineData("shortpad-targets:v1:null")]
    [InlineData("shortpad-targets:v1:[]")]
    [InlineData("shortpad-targets:v1:[null]")]
    [InlineData("shortpad-targets:v1:[{\"Path\":\"\"}]")]
    public void MalformedTargetListsAreRejected(string location)
    {
        Assert.False(FileTargets.TryDecode(location, out var targets));
        Assert.Empty(targets);
    }

    [Fact]
    public void TryDecodePreservesPlainPathsAndStructuredTargets()
    {
        Assert.True(FileTargets.TryDecode(@"C:\plain.txt", out var plain));
        Assert.Equal(new FileTarget(@"C:\plain.txt"), Assert.Single(plain));
        FileTarget[] expected = [new(@"C:\a.exe", "--test"), new(@"D:\b.txt")];
        Assert.True(FileTargets.TryDecode(FileTargets.Encode(expected), out var actual));
        Assert.Equal(expected, actual);
    }
}
