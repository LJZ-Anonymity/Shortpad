using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests;

public class SettingsPageIdTests
{
    [Theory]
    [InlineData(111, SettingsPageId.Convention)]
    [InlineData(121, SettingsPageId.PanelTriggers)]
    [InlineData(131, SettingsPageId.FunctionShortcuts)]
    [InlineData(141, SettingsPageId.Blacklist)]
    [InlineData(151, SettingsPageId.Appearance)]
    [InlineData(161, SettingsPageId.About)]
    [InlineData(162, SettingsPageId.Privacy)]
    [InlineData(211, SettingsPageId.Mcp)]
    [InlineData(311, SettingsPageId.Extensions)]
    [InlineData(0, SettingsPageId.Convention)]
    [InlineData(-1, SettingsPageId.Convention)]
    [InlineData(999, SettingsPageId.Convention)]
    public void StoredPageIdsRemainCompatible(int stored, SettingsPageId expected)
    {
        Assert.Equal(expected, SettingsPageIds.FromStored(stored));
    }
}