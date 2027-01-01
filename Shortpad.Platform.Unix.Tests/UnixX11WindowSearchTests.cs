using Shortpad.Platform.Interaction;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class UnixX11WindowSearchTests
{
    [Theory]
    [InlineData("0x01234567  0 123 host 中文窗口 标题", true)]
    [InlineData("0x01234567 -1 123 HOST Terminal", true)]
    [InlineData("0x01234567  0 123 remote Title", false)]
    [InlineData("0x01234567  0 0 host Title", false)]
    [InlineData("0x00000000  0 123 host Title", false)]
    [InlineData("0x01234567  0 123 host ", false)]
    public void ParsesOnlyLocalIdentifiedWindows(string row, bool expected)
    {
        Assert.Equal(expected, UnixX11WindowSearch.TryParse(row, "host", out _, out _, out _));
    }

    [Fact]
    public void ActivationRechecksTitleProcessAndStartTime()
    {
        const uint pid = 123456;
        if (pid == Environment.ProcessId) return;
        string rows = $"0x00000042  0 {pid} host 原始窗口";
        long start = 10;
        var activated = new List<nint>();
        var search = new UnixX11WindowSearch(_ => rows, h => { activated.Add(h); return true; },
            _ => ("app", start), "host");
        OpenWindowTarget target = Assert.Single(search.Snapshot(default));
        Assert.True(search.Activate(target));
        start++;
        Assert.False(search.Activate(target));
        start--;
        rows = $"0x00000042  0 {pid} host 新窗口";
        Assert.False(search.Activate(target));
        rows = "";
        Assert.False(search.Activate(target));
        Assert.Equal(new nint[] { 0x42 }, activated);
    }

    [Fact]
    public void CancellationAndMissingIdentityReturnNoTargets()
    {
        var search = new UnixX11WindowSearch(_ => "0x00000042 0 123 host Title", _ => true, _ => null, "host");
        Assert.Empty(search.Snapshot(default));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Empty(search.Snapshot(cancellation.Token));
        Assert.Null(search.Read(0));
    }
}
