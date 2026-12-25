using Shortpad.Contracts.Constants;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using System.IO;
using System.Text.Json;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 跨进程协议（主程序 ↔ PluginHost）的兼容性回归。
/// 这些断言一旦失败，说明破坏的是已发布的契约，而不是内部实现。
/// </summary>
public class HostProtocolTests
{
    [Theory]
    [InlineData("LoadExtension")]
    [InlineData("LoadPlugin")]
    public void LegacyAndCurrentPluginActionNames_AreReadable(string name)
    {
        Assert.True(ActionTypeNames.TryParse(name, out var type));
        Assert.Equal(ActionType.LoadPlugin, type);
        Assert.Equal(5, (int)type);
    }
    [Fact]
    public void ProtocolVersion_IsExplicitlyPinned()
    {
        // 改动这里必须同时升级 Version，并确认旧宿主会被握手拒绝
        Assert.Equal(5, HostProtocol.Version);
    }

    [Fact]
    public void MessageKind_OrdinalsArePartOfTheWireFormat()
    {
        // 信封用默认 JSON 选项序列化，枚举写成数字，因此成员顺序即协议
        Assert.Equal(0, (int)MessageKind.Request);
        Assert.Equal(1, (int)MessageKind.Response);
        Assert.Equal(2, (int)MessageKind.Event);
    }

    [Fact]
    public void Envelope_RoundTripsWithNumericKind()
    {
        var envelope = new HostEnvelope("req-1", MessageKind.Response, "result",
            JsonSerializer.SerializeToElement(new { ok = true }));

        string json = JsonSerializer.Serialize(envelope);
        Assert.Contains("\"Kind\":1", json); // 数字而非 "Response"，改动会破坏旧宿主

        var back = JsonSerializer.Deserialize<HostEnvelope>(json);
        Assert.NotNull(back);
        Assert.Equal(envelope.RequestId, back!.RequestId);
        Assert.Equal(envelope.Kind, back.Kind);
        Assert.Equal(envelope.Type, back.Type);
        Assert.True(back.Payload!.Value.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void Envelope_AllowsMissingPayload()
    {
        var envelope = new HostEnvelope("req-2", MessageKind.Event, "ping");

        var back = JsonSerializer.Deserialize<HostEnvelope>(JsonSerializer.Serialize(envelope));

        Assert.NotNull(back);
        Assert.Null(back!.Payload);
    }

    [Fact]
    public void HandshakeRequest_CarriesClientVersion()
    {
        var request = new HandshakeRequest(HostProtocol.Version);

        var back = JsonSerializer.Deserialize<HandshakeRequest>(JsonSerializer.Serialize(request));

        Assert.Equal(HostProtocol.Version, back!.ClientVersion);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("../escape")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("..%2Fetc")]
    public void InvalidPluginIds_AreRejected(string id)
    {
        Assert.False(HostProtocol.IsValidPluginId(id));
    }

    [Theory]
    [InlineData("demo")]
    [InlineData("my.ext")]
    [InlineData("my-ext.v2")]
    [InlineData("a1.b2.c3")]
    public void ValidPluginIds_AreAccepted(string id)
    {
        Assert.True(HostProtocol.IsValidPluginId(id));
    }

    [Fact]
    public void PluginDataDirectory_StaysInsideRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "ext-root");

        string dir = HostProtocol.GetPluginDataDirectory(root, "demo");

        Assert.StartsWith(Path.GetFullPath(root), dir, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("demo", dir, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("..")]
    [InlineData("nested/../../outside")]
    public void PluginDataDirectory_RejectsTraversal(string id)
    {
        string root = Path.Combine(Path.GetTempPath(), "ext-root");

        Assert.ThrowsAny<ArgumentException>(() => HostProtocol.GetPluginDataDirectory(root, id));
    }

    [Fact]
    public void ExtensionDataDirectory_RejectsEmptyRoot()
    {
        Assert.ThrowsAny<ArgumentException>(() => HostProtocol.GetPluginDataDirectory("", "demo"));
    }

    [Fact]
    public void ErrorCodes_AreDistinctAndNonEmpty()
    {
        var codes = new[]
        {
            HostProtocol.ErrorVersionMismatch,
            HostProtocol.ErrorInvalidEnvelope,
            HostProtocol.ErrorUnknownCommand,
            HostProtocol.ErrorCommandTimeout,
            HostProtocol.ErrorConnectionLost,
            HostProtocol.ErrorHandshakeFailed,
            HostProtocol.ErrorDeserialize,
            HostProtocol.ErrorInvalidPluginId,
            HostProtocol.ErrorHostApiTooOld
        };

        Assert.All(codes, code => Assert.False(string.IsNullOrWhiteSpace(code)));
        Assert.Equal(codes.Length, codes.Distinct().Count()); // 错误码重复会让诊断失真
    }
}
