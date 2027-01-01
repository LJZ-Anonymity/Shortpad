using System.Diagnostics;
using Xunit;

namespace Shortpad.Platform.Unix.Tests;

public sealed class UnixClipboardTests
{
    [Fact]
    public void SelectsDesktopToolWithoutPuttingTextInArguments()
    {
        string tool = Path.Combine(Path.GetTempPath(), "wl-copy");
        var start = UnixClipboardPlan.Create(false, "wayland-0", ":0", name => name == "wl-copy" ? tool : null);
        Assert.Equal(tool, start.FileName);
        Assert.True(start.RedirectStandardInput);
        Assert.False(start.UseShellExecute);
        Assert.Equal(new[] { "--type", "text/plain;charset=utf-8" }, start.ArgumentList);
    }

    [Fact]
    public void FallsBackToX11AndRejectsMissingTools()
    {
        string tool = Path.Combine(Path.GetTempPath(), "xsel");
        var start = UnixClipboardPlan.Create(false, "wayland-0", ":0", name => name == "xsel" ? tool : null);
        Assert.Equal(new[] { "--clipboard", "--input" }, start.ArgumentList);
        Assert.Throws<PlatformNotSupportedException>(() => UnixClipboardPlan.Create(false, null, null, _ => null));
        Assert.Throws<PlatformNotSupportedException>(() => UnixClipboardPlan.Create(false, "wayland-0", null, _ => "relative"));
        Assert.Equal("/usr/bin/pbcopy", UnixClipboardPlan.Create(true, null, null, _ => null).FileName);
    }

    [Fact]
    public async Task WritesToChildAndReportsFailure()
    {
        bool windows = OperatingSystem.IsWindows();
        ProcessStartInfo Start(bool fail)
        {
            var start = new ProcessStartInfo
            {
                FileName = windows ? "cmd.exe" : "/bin/sh", UseShellExecute = false, RedirectStandardInput = true,
                StandardInputEncoding = new System.Text.UTF8Encoding(false), CreateNoWindow = true
            };
            if (windows) { start.ArgumentList.Add("/d"); start.ArgumentList.Add("/c"); start.ArgumentList.Add(fail ? "exit /b 3" : "set /p value= >nul"); }
            else { start.ArgumentList.Add("-c"); start.ArgumentList.Add(fail ? "exit 3" : "cat >/dev/null"); }
            return start;
        }
        await UnixTextClipboard.WriteToProcess(Start(false), "测试文本", TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<IOException>(() => UnixTextClipboard.WriteToProcess(Start(true), "", TimeSpan.FromSeconds(5)));
    }
}
