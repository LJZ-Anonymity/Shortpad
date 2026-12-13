using Shortpad.Mcp;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// MCP 服务的安全边界回归。不启动真实服务，只校验配置层面的准入规则。
/// </summary>
public class McpServerSecurityTests
{
    [Theory]
    [InlineData(true, "")]
    [InlineData(true, "   ")]
    [InlineData(true, null)]
    public void LanAccessWithoutToken_IsRejected(bool allowLanAccess, string? token)
    {
        Assert.True(McpServerManager.RequiresAccessToken(allowLanAccess, token));
    }

    [Fact]
    public void LanAccessWithToken_IsAllowed()
    {
        Assert.False(McpServerManager.RequiresAccessToken(true, "a-secure-token"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void LoopbackWithoutToken_IsAllowed(string? token)
    {
        // 仅监听 127.0.0.1 时，无令牌等价于"只有本机可访问"
        Assert.False(McpServerManager.RequiresAccessToken(false, token));
    }

    [Fact]
    public async Task StartAsync_Throws_WhenLanEnabledWithoutToken()
    {
        var manager = CreateManager();

        var options = new McpServerOptions(AllowLanAccess: true, AccessToken: "");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => manager.StartAsync(options));

        Assert.Contains("访问令牌", ex.Message);
    }

    [Fact]
    public async Task StartAsync_RejectsOutOfRangePort()
    {
        var manager = CreateManager();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => manager.StartAsync(new McpServerOptions(Port: 80)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => manager.StartAsync(new McpServerOptions(Port: 70000)));
    }

    private static McpServerManager CreateManager() => McpServerManager.Instance;
}
