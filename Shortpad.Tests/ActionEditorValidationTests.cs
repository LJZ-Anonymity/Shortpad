using System.Windows.Input;
using Shortpad.Contracts.Models;
using Shortpad.Services.Actions;
using Xunit;

namespace Shortpad.Tests;

public sealed class ActionEditorValidationTests
{
    [Theory]
    [InlineData(ActionType.OpenFile, null, false)]
    [InlineData(ActionType.OpenFile, "  ", false)]
    [InlineData(ActionType.OpenFile, @"C:\offline\file.txt", true)]
    [InlineData(ActionType.OpenUri, "steam://run/123", true)]
    [InlineData(ActionType.OpenWebsite, "https://", false)]
    [InlineData(ActionType.OpenWebsite, " HTTP:// ", false)]
    [InlineData(ActionType.OpenWebsite, "https://example.com", true)]
    [InlineData(ActionType.LoadExtension, "", false)]
    public void ReadinessRejectsEmptyTargetsWithoutRequiringExistingFiles(ActionType type, string? location, bool expected) =>
        Assert.Equal(expected, ActionEditorValidation.IsReady(type, location));

    [Fact]
    public void TypingSDoesNotSaveText()
    {
        Assert.False(ActionEditorValidation.IsSaveShortcut(Key.S, ModifierKeys.None, true));
        Assert.True(ActionEditorValidation.IsSaveShortcut(Key.S, ModifierKeys.Control, true));
        Assert.True(ActionEditorValidation.IsSaveShortcut(Key.S, ModifierKeys.None, false));
        Assert.False(ActionEditorValidation.IsSaveShortcut(Key.S, ModifierKeys.Alt, false));
        Assert.False(ActionEditorValidation.IsSaveShortcut(Key.C, ModifierKeys.Control, false));
    }
}
