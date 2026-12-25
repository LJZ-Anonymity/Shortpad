using System;
using Shortpad.Helpers.Common;
using Xunit;

namespace Shortpad.Tests;

public class RadialMenuHitTestTests
{
    [Theory]
    [InlineData(0, -30, 0)]
    [InlineData(30, -30, 1)]
    [InlineData(30, 0, 2)]
    [InlineData(30, 30, 3)]
    [InlineData(0, 30, 4)]
    [InlineData(-30, 30, 5)]
    [InlineData(-30, 0, 6)]
    [InlineData(-30, -30, 7)]
    public void Directions(double x, double y, int expected)
        => Assert.Equal((RadialDirection)expected, RadialMenuHitTest.Hit(new(0, 0), new(x, y), 12));

    [Theory]
    [InlineData(22.499, 0)]
    [InlineData(22.501, 1)]
    [InlineData(-22.499, 0)]
    [InlineData(-22.501, 7)]
    [InlineData(157.499, 3)]
    [InlineData(157.501, 4)]
    public void Boundaries(double degrees, int sector)
    {
        double a = degrees * Math.PI / 180;
        Assert.Equal((RadialDirection)sector, RadialMenuHitTest.Hit(new(0, 0),
            new(50 * Math.Sin(a), -50 * Math.Cos(a)), 12));
    }

    [Fact]
    public void InvalidAndCenter()
    {
        Assert.Null(RadialMenuHitTest.Hit(new(-20, -20), new(-20, -32), 12));
        Assert.Null(RadialMenuHitTest.Hit(default, new(double.NaN, 0), 12));
        Assert.Null(RadialMenuHitTest.Hit(new(-double.MaxValue, 0), new(double.MaxValue, 0), 12));
        Assert.True(RadialMenuHitTest.TryDistance(default, new(1e200, 1e200), out _));
    }
}
