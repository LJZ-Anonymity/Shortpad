using Shortpad.UI.Converters;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 尺寸转换器的等价性测试。
/// 宽与高原先是两份逐字重复的算法，合并为共享基类后，
/// 这里固定住外部可见行为，避免重构悄悄改变布局计算。
/// </summary>
public sealed class GridSizeConverterTests
{
    private static object Convert(GridLengthFromCellsConverter converter, object[] values, string? parameter)
        => converter.Convert(values, typeof(double), parameter!, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Width_UsesFourColumnsByDefault()
    {
        // 40 * 4 + 2 * 3 = 166
        Assert.Equal(166.0, Convert(new GridWidthConverter(), new object[] { 40.0, 2.0 }, null));
    }

    [Fact]
    public void Height_UsesThreeRowsByDefault()
    {
        // 40 * 3 + 2 * 2 = 124
        Assert.Equal(124.0, Convert(new GridHeightConverter(), new object[] { 40.0, 2.0 }, null));
    }

    [Theory]
    [InlineData("4", 166.0)]
    [InlineData("3", 124.0)]
    [InlineData("1", 40.0)]
    [InlineData("2", 82.0)]
    public void ParameterOverridesDefaultCount(string parameter, double expected)
    {
        // 显式参数必须覆盖默认数量，所有现有调用点都依赖这一点
        Assert.Equal(expected, Convert(new GridWidthConverter(), new object[] { 40.0, 2.0 }, parameter));
        Assert.Equal(expected, Convert(new GridHeightConverter(), new object[] { 40.0, 2.0 }, parameter));
    }

    [Fact]
    public void NonNumericValues_ReturnZero()
    {
        // 绑定尚未求值时会传入非数值，此时应得到 0 而不是抛异常
        Assert.Equal(0.0, Convert(new GridWidthConverter(), new object[] { "x", 2.0 }, "4"));
        Assert.Equal(0.0, Convert(new GridWidthConverter(), new object[] { 40.0 }, "4"));
    }

    [Fact]
    public void NumericStrings_AreParsed()
    {
        // 原实现用 double.TryParse 读字符串，这一行为需保留
        Assert.Equal(166.0, Convert(new GridWidthConverter(), new object[] { "40", "2" }, "4"));
    }

    [Fact]
    public void InvalidParameter_FallsBackToDefault()
    {
        // 参数不是整数时退回各自的默认数量
        Assert.Equal(166.0, Convert(new GridWidthConverter(), new object[] { 40.0, 2.0 }, "abc"));
        Assert.Equal(124.0, Convert(new GridHeightConverter(), new object[] { 40.0, 2.0 }, "abc"));
    }
}
