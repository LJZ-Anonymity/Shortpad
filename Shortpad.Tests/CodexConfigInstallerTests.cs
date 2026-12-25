using System.IO;
using Shortpad.Mcp;
using Xunit;

namespace Shortpad.Tests;

public sealed class CodexConfigInstallerTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "shortpad-codex-test-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(dir, "config.toml");
    public CodexConfigInstallerTests() => Directory.CreateDirectory(dir);

    [Fact]
    public void MergePreservesOtherServersCommentsAndSupportsManagedUpdate()
    {
        const string original = "# keep comment\nmodel = \"test\"\n[mcp_servers.other]\nurl = \"http://localhost:1234\"\n";
        File.WriteAllText(FilePath, original);
        string backup = CodexConfigInstaller.WriteConfig(FilePath, 37125, true);
        Assert.Equal(original, File.ReadAllText(backup));
        string first = File.ReadAllText(FilePath);
        Assert.StartsWith(original, first);
        Assert.Contains("bearer_token_env_var = \"SHORTPAD_MCP_TOKEN\"", first);
        CodexConfigInstaller.WriteConfig(FilePath, 37126, false);
        string second = File.ReadAllText(FilePath);
        Assert.StartsWith(original, second);
        Assert.Contains(":37126/mcp", second);
        Assert.DoesNotContain("bearer_token_env_var", second);
        Assert.Single(second.Split("[mcp_servers.shortpad]").Skip(1));
    }

    [Theory]
    [InlineData("[mcp_servers.shortpad]\nurl = \"http://other\"\n")]
    [InlineData("mcp_servers.shortpad.url = \"http://other\"\n")]
    [InlineData("[broken\n")]
    [InlineData("# >>> Shortpad managed MCP >>>\n[mcp_servers.shortpad]\nurl = \"http://other\"\n# <<< Shortpad managed MCP <<<\n")]
    public void InvalidOrConflictingFilesAreUntouched(string original)
    {
        File.WriteAllText(FilePath, original);
        Assert.ThrowsAny<Exception>(() => CodexConfigInstaller.WriteConfig(FilePath, 37125, true));
        Assert.Equal(original, File.ReadAllText(FilePath));
    }

    [Fact]
    public void ConcurrentEditIsPreserved()
    {
        File.WriteAllText(FilePath, "model = \"old\"\n");
        Assert.Throws<IOException>(() => CodexConfigInstaller.WriteConfig(FilePath, 37125, true,
            () => File.WriteAllText(FilePath, "model = \"new\"\n")));
        Assert.Equal("model = \"new\"\n", File.ReadAllText(FilePath));
    }

    [Fact]
    public async Task TokenPersistenceRequiresConsent()
    {
        var result = await CodexConfigInstaller.InstallAsync(37125, "fake-test-token", false);
        Assert.Equal("consent_required", result.Code);
        Assert.DoesNotContain("fake-test-token", result.Message);
    }

    public void Dispose() => Directory.Delete(dir, recursive: true);
}
