using System.Net;
using Shortpad.Services.WebsiteIcons;
using Xunit;

namespace Shortpad.Tests;

public sealed class WebsiteIconTests
{
    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("fc00::1", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    public void PublicAddressValidation(string address, bool expected)
        => Assert.Equal(expected, WebsiteIconFetcher.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://user:pass@example.com")]
    [InlineData("https://example.com:1234")]
    public async Task InvalidOriginsReturnNullWithoutNetwork(string url)
        => Assert.Null(await WebsiteIconFetcher.GetAsync(url));

    [Fact]
    public void DeclaredCdnIconIsAcceptedAndUntrustedLinksAreRejected()
    {
        var origin = new Uri("https://discord.com/");
        const string html = """
            <link rel="shortcut icon" href="https://cdn.prod.website-files.com/site/icon.png?tracking=1">
            <link rel="apple-touch-icon" href="/touch.png">
            <link rel="icon" href="https://127.0.0.1/private.png">
            <link rel="icon" href="https://example.org/icon.png">
            """;
        var links = WebsiteIconFetcher.IconLinks(origin, html);
        Assert.Equal(2, links.Count);
        Assert.Equal("https://cdn.prod.website-files.com/site/icon.png", links[0].AbsoluteUri);
        Assert.Equal("https://discord.com/touch.png", links[1].AbsoluteUri);
    }

    [Fact]
    public void PngHeaderAcceptsSmallImagesAndRejectsOversizedImages()
    {
        byte[] header = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82,
            0, 0, 0, 32, 0, 0, 0, 32];
        Assert.True(WebsiteIconFetcher.ValidHeader(header));
        header[18] = 3;
        Assert.False(WebsiteIconFetcher.ValidHeader(header));
    }
}
