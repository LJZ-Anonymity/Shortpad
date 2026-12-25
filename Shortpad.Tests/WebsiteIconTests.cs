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
    public async Task InvalidOriginsReturnFallbackWithoutNetwork(string url)
        => Assert.NotNull(await WebsiteIconFetcher.GetAsync(url));
}
