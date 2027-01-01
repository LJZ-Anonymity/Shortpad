using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Shortpad.Plugins.Marketplace;
using Xunit;

namespace Shortpad.Tests;

public class MarketCatalogTests
{
    [Fact]
    public void ProvenanceRequiresRepositoryWorkflowAndReleaseTag()
    {
        var plugin = new MarketPlugin("com.example.hello", "Hello", "Example", "", "MIT",
            "https://github.com/example/hello", []);
        var release = new MarketVersion("1.0.0", 1, ["windows"],
            "https://github.com/example/hello/releases/download/v1.0.0/Hello.dll", new string('a', 64), 123);
        var entry = new MarketEntry(plugin, release);
        var args = MarketProvenanceVerifier.VerificationArguments("Hello.dll", entry);
        Assert.Contains("example/hello/.github/workflows/release.yml", args);
        Assert.Contains("refs/tags/v1.0.0", args);
        Assert.Contains("--deny-self-hosted-runners", args);
        Assert.Throws<InvalidDataException>(() => MarketProvenanceVerifier.VerificationArguments("Hello.dll",
            entry with { Release = release with { Url = "https://github.com/other/hello/releases/download/v1/Hello.dll" } }));
    }

    [Fact]
    public void GitHubCliSearchRequiresAbsolutePathAndSupportsCustomInstall()
    {
        string root = Path.Combine(Path.GetTempPath(), "Shortpad-gh-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string custom = Path.Combine(root, "Custom");
            Directory.CreateDirectory(custom);
            string gh = Path.Combine(custom, "gh.exe");
            File.WriteAllText(gh, "fixture only");
            Assert.Null(MarketProvenanceVerifier.FindGitHubCli(root, ".;relative"));
            Assert.Equal(gh, MarketProvenanceVerifier.FindGitHubCli(root, ".;" + custom));
            string standard = Path.Combine(root, "GitHub CLI");
            Directory.CreateDirectory(standard);
            string standardGh = Path.Combine(standard, "gh.exe");
            File.WriteAllText(standardGh, "fixture only");
            Assert.Equal(standardGh, MarketProvenanceVerifier.FindGitHubCli(root, custom));
        }
        finally
        {
            foreach (string directory in Directory.GetDirectories(root))
            {
                foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                Directory.Delete(directory);
            }
            Directory.Delete(root);
        }
    }

    [Theory]
    [InlineData("1.1.0", "1.0.9", 1)]
    [InlineData("1.0.0", "1.0.0-rc.1", 1)]
    [InlineData("1.0.0-rc.10", "1.0.0-rc.2", 1)]
    [InlineData("1.0.0-beta", "1.0.0", -1)]
    [InlineData("1.0.0", "1.0.0", 0)]
    public void ComparesInstalledVersions(string available, string installed, int expected)
    {
        Assert.Equal(expected, Math.Sign(MarketVersionStatus.Compare(available, installed)!.Value));
    }

    [Fact]
    public void UnknownInstalledVersionIsNotAnUpdate()
    {
        Assert.Null(MarketVersionStatus.Compare("1.0.0", "unknown"));
    }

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
