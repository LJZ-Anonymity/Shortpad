using Shortpad.Helpers.Common;
using Xunit;

namespace Shortpad.Tests;

public sealed class SearchInputParsingTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("example.com", "https://example.com")]
    [InlineData("  Example.COM/Path?q=1#frag  ", "https://Example.COM/Path?q=1#frag")]
    [InlineData("github.com/user/repo?tab=readme#top", "https://github.com/user/repo?tab=readme#top")]
    [InlineData("https://github.com/foo/bar", "https://github.com/foo/bar")]
    [InlineData("HTTP://Example.com/Path?A=B", "http://Example.com/Path?A=B")]
    [InlineData("https://user:pass@example.com:8443/p?q=1", "https://user:pass@example.com:8443/p?q=1")]
    [InlineData("https:// example.com/path", "https://example.com/path")]
    [InlineData("https://example.com/a b", "https://example.com/a b")]
    [InlineData("http:example.com", "http://example.com")]
    [InlineData("https:/example.com", "https://example.com")]
    [InlineData("//example.com/a", "https://example.com/a")]
    [InlineData("chatgpt", "https://chatgpt.com")]
    [InlineData("ChatGPT. com", "https://ChatGPT.com")]
    [InlineData("example.test", "https://example.test")]
    [InlineData("example.com:8080/path", "https://example.com:8080/path")]
    [InlineData("localhost", "https://localhost")]
    [InlineData("localhost:3000/path", "https://localhost:3000/path")]
    [InlineData("192.168.1.1", "https://192.168.1.1")]
    [InlineData("192.168.1.1:8080/x", "https://192.168.1.1:8080/x")]
    [InlineData("[::1]:8080/x", "https://[::1]:8080/x")]
    [InlineData("::1", "https://[::1]")]
    [InlineData("mailto:user@example.com", "mailto:user@example.com")]
    [InlineData("ftp://files.example.com/a", "ftp://files.example.com/a")]
    [InlineData("file:///C:/foo", "file:///C:/foo")]
    [InlineData("ms-settings:display", "ms-settings:display")]
    [InlineData("C:\\Windows", "C:\\Windows")]
    [InlineData("https://", "")]
    [InlineData("://example.com", "")]
    [InlineData("example.com:abc", "")]
    [InlineData("example.com:65536", "")]
    public void NormalizeUrlFromInput_PreservesUrlComponentsAndRejectsInvalid(string? input, string expected)
    {
        Assert.Equal(expected, DomainHelper.NormalizeUrlFromInput(input));
    }

    [Theory]
    [InlineData(null, "", "")]
    [InlineData("   ", "", "")]
    [InlineData("notepad", "notepad", "")]
    [InlineData("cmd /c echo hi", "cmd", "/c echo hi")]
    [InlineData("  notepad \"C:\\a b.txt\"  ", "notepad", "\"C:\\a b.txt\"")]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --arg \"value with space\"",
        "C:\\Program Files\\App\\app.exe", "--arg \"value with space\"")]
    [InlineData("\"C:\\Program Files\\App\\app.exe\"", "C:\\Program Files\\App\\app.exe", "")]
    [InlineData("notepad\tC:\\a.txt", "notepad", "C:\\a.txt")]
    public void SplitCommand_PreservesQuotedPathAndArguments(string? command, string expectedFile, string expectedArgs)
    {
        var parts = CommandLineHelper.SplitCommand(command);
        Assert.Equal(expectedFile, parts.FileName);
        Assert.Equal(expectedArgs, parts.Arguments);
    }

    [Fact]
    public void SplitCommand_UnquotedPathWithSpaces_KeepsLegacySplitAtFirstWhitespace()
    {
        var parts = CommandLineHelper.SplitCommand("C:\\Program Files\\app.exe /x");
        Assert.Equal("C:\\Program", parts.FileName);
        Assert.Equal("Files\\app.exe /x", parts.Arguments);
    }
}
