using Shortpad.Helpers.Common;
using Xunit;

namespace Shortpad.Tests;

public sealed class DataSizeHelperTests
{
    [Theory]
    [InlineData(0L, "0 B")]
    [InlineData(1023L, "1023 B")]
    [InlineData(1024L, "1 KB")]
    [InlineData(1048576L, "1 MB")]
    [InlineData(2147483648L, "2 GB")]
    public void FormatsOriginalByteCount(long bytes, string expected)
    {
        Assert.Equal(expected, DataSizeHelper.FormatBytes(bytes));
    }
}
