using System.IO;
using Shortpad.Contracts.Launching;
using Shortpad.Platform.Windows.Launching;
using Xunit;

namespace Shortpad.Tests;

public sealed class WindowsActionLauncherTests
{
    [Fact]
    public async Task UnknownKind_ReturnsFailureWithoutLaunching()
    {
        var launcher = new ProcessActionLauncher(Path.GetTempPath());
        var result = await launcher.LaunchAsync(new LaunchRequest { Kind = (LaunchKind)(-1) });
        Assert.False(result.Success);
    }

    [Fact]
    public async Task CancelledRequest_DoesNotLaunch()
    {
        var launcher = new ProcessActionLauncher(Path.GetTempPath());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            launcher.LaunchAsync(new LaunchRequest { Kind = (LaunchKind)(-1) }, cancellation.Token));
    }
}
