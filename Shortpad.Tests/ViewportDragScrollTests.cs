using Shortpad.Helpers.UI;
using Xunit;

namespace Shortpad.Tests;

public sealed class ViewportDragScrollTests
{
    [Theory]
    [InlineData(0, 400, 50, 200, 34)]
    [InlineData(400, 400, 50, 200, 66)]
    [InlineData(200, 400, 50, 200, 50)]
    [InlineData(0, 400, 0, 200, 0)]
    [InlineData(400, 400, 200, 200, 200)]
    [InlineData(-1, 400, 50, 200, 50)]
    [InlineData(399, 400, 50, 0, 50)]
    [InlineData(10, 0, 50, 200, 50)]
    public void Offset_RespectsViewportAndBounds(double x, double width, double offset, double max, double expected)
        => Assert.Equal(expected, ViewportDragScroll.NextOffset(x, width, offset, max));

    [Fact]
    public void HoldingAtEdge_ContinuesAndAcceleratesNearerTheEdge()
    {
        double near = ViewportDragScroll.NextOffset(395, 400, 0, 500);
        double far = ViewportDragScroll.NextOffset(370, 400, 0, 500);
        Assert.True(near > far && far > 0);
        double next = ViewportDragScroll.NextOffset(395, 400, near, 500);
        Assert.True(next > near);
        Assert.Equal(500, ViewportDragScroll.NextOffset(400, 400, 495, 500));
        Assert.True(ViewportDragScroll.NextOffset(4, 32, 50, 100) < 50);
    }
}
