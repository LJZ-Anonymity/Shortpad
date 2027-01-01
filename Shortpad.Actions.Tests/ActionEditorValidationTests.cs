using Shortpad.Contracts.Models;
using Shortpad.Actions;
using Xunit;

namespace Shortpad.Actions.Tests;

public sealed class ActionEditorValidationTests
{
    [Theory]
    [InlineData(null, 3, 0)]
    [InlineData("", 3, 0)]
    [InlineData("bad", 3, 0)]
    [InlineData("-1", 3, 0)]
    [InlineData("3", 3, 0)]
    [InlineData("2", 3, 2)]
    [InlineData("0", 0, -1)]
    public void InvalidStoredSelectionsUseDefault(string? value, int count, int expected) =>
        Assert.Equal(expected, ActionEditorValidation.ReadSelectionIndex(value, count));

    [Theory]
    [InlineData(ActionType.OpenFile, null, false)]
    [InlineData(ActionType.OpenFile, "  ", false)]
    [InlineData(ActionType.OpenFile, @"C:\offline\file.txt", true)]
    [InlineData(ActionType.OpenUri, "steam://run/123", true)]
    [InlineData(ActionType.OpenWebsite, "https://", false)]
    [InlineData(ActionType.OpenWebsite, " HTTP:// ", false)]
    [InlineData(ActionType.OpenWebsite, "https://example.com", true)]
    [InlineData(ActionType.LoadPlugin, "", false)]
    public void ReadinessRejectsEmptyTargetsWithoutRequiringExistingFiles(ActionType type, string? location, bool expected) =>
        Assert.Equal(expected, ActionEditorValidation.IsReady(type, location));

}
