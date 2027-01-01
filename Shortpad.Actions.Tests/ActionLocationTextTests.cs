using Shortpad.Actions;
using Xunit;

namespace Shortpad.Actions.Tests;

public sealed class ActionLocationTextTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("\"C:\\Program Files\\app.exe\"", @"C:\Program Files\app.exe")]
    [InlineData("\"C:\\Program Files\\app.exe\" --name \"A B\"", "\"C:\\Program Files\\app.exe\" --name \"A B\"")]
    [InlineData(@"C:\plain.txt", @"C:\plain.txt")]
    [InlineData("\"", "\"")]
    public void UnwrapOnlyRemovesQuotesAroundTheWholePath(string? input, string expected) =>
        Assert.Equal(expected, ActionLocationText.Unwrap(input));
}
