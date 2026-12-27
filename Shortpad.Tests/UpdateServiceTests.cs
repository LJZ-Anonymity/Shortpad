using System.Text;
using Shortpad.Services.Updates;
using Xunit;

namespace Shortpad.Tests;

public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData("v2.4.0", "2.4.0.0")]
    [InlineData("2.10", "2.10.0.0")]
    [InlineData("2.4.1.3", "2.4.1.3")]
    public void VersionsAreNormalized(string input, string expected)
    {
        Assert.True(UpdateService.TryVersion(input, out var version));
        Assert.Equal(expected, version.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("v2.4.0-rc.1")]
    [InlineData("not-a-version")]
    public void InvalidVersionsAreRejected(string input) => Assert.False(UpdateService.TryVersion(input, out _));

    [Fact]
    public void ReleaseUsesFixedRepositoryAndRejectsPrereleases()
    {
        var release = UpdateService.ParseRelease(Encoding.UTF8.GetBytes(
            """{"tag_name":"v2.4.0","published_at":"2026-12-27T00:00:00Z","body":"Notes","html_url":"https://evil.example/"}"""));
        Assert.NotNull(release);
        Assert.Equal("2.4.0", release.Version);
        Assert.Equal("github.com", release.Page.Host);
        Assert.Equal("Notes", release.Notes);
        Assert.Null(UpdateService.ParseRelease(Encoding.UTF8.GetBytes(
            """{"tag_name":"v2.4.0","prerelease":true}""")));
        Assert.Null(UpdateService.ParseRelease(Encoding.UTF8.GetBytes("""{"tag_name":42}""")));
    }
}
