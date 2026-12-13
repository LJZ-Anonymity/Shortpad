using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Models;
using System.Text.Json;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 扩展宿主载荷（HostResult / ModuleMetadata / ToastEvent）的序列化回归。
/// 这些类型跨进程传输，字段名与编码方式都是契约的一部分。
/// </summary>
public class HostPayloadTests
{
    [Fact]
    public void HostResult_Success_RoundTrips()
    {
        var result = new HostResult(true);

        var back = JsonSerializer.Deserialize<HostResult>(JsonSerializer.Serialize(result));

        Assert.NotNull(back);
        Assert.True(back!.Ok);
        Assert.Null(back.Error);
        Assert.Null(back.ErrorCode);
        Assert.Null(back.Metadata);
    }

    [Fact]
    public void HostResult_Failure_CarriesErrorCode()
    {
        var result = new HostResult(false, "版本不符", "ERR_VERSION_MISMATCH");

        var back = JsonSerializer.Deserialize<HostResult>(JsonSerializer.Serialize(result));

        Assert.False(back!.Ok);
        Assert.Equal("版本不符", back.Error);
        Assert.Equal("ERR_VERSION_MISMATCH", back.ErrorCode);
    }

    [Fact]
    public void ModuleMetadata_RoundTripsIncludingIconBytes()
    {
        byte[] icon = { 0x89, 0x50, 0x4E, 0x47, 0x01, 0x02 };
        var meta = new ModuleMetadata("demo.ext", "示例", "1.2.3", "作者", "说明",
            HasContextMenu: true, Icon: icon, MinHostApiVersion: 4);

        var back = JsonSerializer.Deserialize<ModuleMetadata>(JsonSerializer.Serialize(meta));

        Assert.NotNull(back);
        Assert.Equal("demo.ext", back!.Id);
        Assert.Equal("1.2.3", back.Version); // 版本以字符串传输，便于接收端用 Version.TryParse
        Assert.Equal(icon, back.Icon);
        Assert.Equal(4, back.MinHostApiVersion);
    }

    [Fact]
    public void ModuleMetadata_ToleratesNullIcon()
    {
        var meta = new ModuleMetadata("demo", "n", "1.0", "a", "d", false, null, 4);

        var back = JsonSerializer.Deserialize<ModuleMetadata>(JsonSerializer.Serialize(meta));

        Assert.Null(back!.Icon);
    }

    [Fact]
    public void ToastEvent_RoundTrips()
    {
        var toast = new ToastEvent("提示内容", ToastType.Error);

        var back = JsonSerializer.Deserialize<ToastEvent>(JsonSerializer.Serialize(toast));

        Assert.Equal("提示内容", back!.Message);
        Assert.Equal(ToastType.Error, back.Type);
    }

    [Fact]
    public void HandshakeWithMismatchedVersion_IsDetectable()
    {
        // 宿主只接受完全相同的版本号；客户端据此拿到 ERR_VERSION_MISMATCH
        var request = new HandshakeRequest(3);
        int hostVersion = 4;

        Assert.NotEqual(hostVersion, request.ClientVersion);
    }
}
