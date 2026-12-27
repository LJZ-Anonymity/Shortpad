using System.Windows;
using Shortpad.Windows.ToolWindows;
using Xunit;

namespace Shortpad.Tests.UI;

public sealed class ImageCropPositionTests
{
    [Theory]
    [InlineData(-20, -10, 10, 20)]
    [InlineData(900, 900, 410, 320)]
    [InlineData(100, 120, 100, 120)]
    public void Position_StaysWithinImageBounds(double x, double y, double expectedX, double expectedY)
    {
        var position = ImageCropWindow.ClampCropPosition(new Point(x, y), new Rect(10, 20, 600, 450), new Size(200, 150));
        Assert.Equal(new Point(expectedX, expectedY), position);
    }

    [Fact]
    public void OversizedCrop_UsesImageOrigin()
    {
        Assert.Equal(new Point(10, 20), ImageCropWindow.ClampCropPosition(
            new Point(100, 100), new Rect(10, 20, 100, 80), new Size(200, 150)));
    }
}
