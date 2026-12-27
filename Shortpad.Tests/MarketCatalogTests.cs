using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Shortpad.Plugins.Marketplace;
using Xunit;

namespace Shortpad.Tests;

public class MarketCatalogTests
{
    private static object Index(string url, string[] platforms, int api = 5) => new
    {
        schemaVersion = 1,
        plugins = new[]
        {
            new
            {
                id = "com.example.hello", name = "Hello", author = "Example", description = "Greeting",
                license = "MIT", repository = "https://github.com/example/hello",
                versions = new[] { new { version = "1.0.0", minHostApi = api, platforms,
                    url, sha256 = new string('a', 64), size = 1234 } }
            }
        }
    };

    private static async Task<MarketEntry[]> Load(object index)
    {
        string file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(index));
            return await MarketCatalog.LoadAsync(file, CancellationToken.None);
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task LoadsCompatibleRelease()
    {
        var entries = await Load(Index("https://github.com/example/hello/releases/download/v1.0.0/Hello.dll", ["portable"]));
        Assert.Single(entries);
        Assert.Equal("com.example.hello", entries[0].Plugin.Id);
    }

    [Fact]
    public async Task FiltersUnsupportedPlatformsAndApi()
    {
        const string url = "https://github.com/example/hello/releases/download/v1.0.0/Hello.dll";
        Assert.Empty(await Load(Index(url, ["linux"])));
        Assert.Empty(await Load(Index(url, ["windows"], 999)));
    }

    [Fact]
    public async Task FiltersRevokedRelease()
    {
        var index = JsonSerializer.SerializeToNode(Index(
            "https://github.com/example/hello/releases/download/v1.0.0/Hello.dll", ["portable"]))!;
        index["revocations"] = new JsonArray(new JsonObject
        {
            ["id"] = "com.example.hello", ["version"] = "1.0.0",
            ["sha256"] = new string('a', 64), ["reason"] = "Unsafe release"
        });
        Assert.Empty(await Load(index));
    }

    [Theory]
    [InlineData("https://evil.example/Hello.dll")]
    [InlineData("https://github.com/example/other/releases/download/v1/Hello.dll")]
    [InlineData("https://github.com/example/hello/releases/latest/download/Hello.dll")]
    public async Task RejectsUnpinnedOrForeignAsset(string url)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => Load(Index(url, ["portable"])));
    }
}
