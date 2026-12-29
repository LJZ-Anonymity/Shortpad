using System.Data.SQLite;
using System.Windows;
using System.Windows.Controls;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.UI.Media;
using Shortpad.Services.Actions;
using Shortpad.Views.Actions.Editors;
using Shortpad.Windows.AddWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(SharedDatabaseCollection.Name)]
public sealed class ActionEditorLoadingTests
{
    [Theory]
    [InlineData(ActionType.OpenFile)]
    [InlineData(ActionType.OpenWebsite)]
    [InlineData(ActionType.OpenUwpApp)]
    [InlineData(ActionType.OpenUri)]
    [InlineData(ActionType.LoadPlugin)]
    [InlineData(ActionType.OpenActionPage)]
    [InlineData(ActionType.ExecuteCommand)]
    [InlineData(ActionType.TextSnippet)]
    [InlineData(ActionType.ActionSequence)]
    public void EditingTypesPreservePresentationOnLoad(ActionType type)
    {
        WpfTestHost.Run(() =>
        {
            const int id = 987653;
            const string icon = "/Resources/Images/Actions/action_copy.png";
            var db = new ButtonDatabase();
            Assert.Null(db.GetButtonDataByID(id, "common"));
            var data = new ButtonData { ButtonID = id, ActionType = type, Title = "原动作",
                Description = "原说明", ImagePath = icon, Data1 = "0", Data2 = "1", Data3 = "0",
                Location = type == ActionType.ActionSequence
                    ? ActionSequenceFormat.Encode([Guid.NewGuid().ToString("N")]) : "test" };
            AddActionWindow? window = null;
            try
            {
                db.UpdateAction(data, "common");
                window = new AddActionWindow(id, "common", 0);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                var grid = Assert.IsType<Grid>(window.FindName("ActionInfoGrid"));
                var editor = Assert.IsAssignableFrom<UserControl>(Assert.Single(grid.Children));
                if (type != ActionType.LoadPlugin)
                    editor.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Equal("原动作", window.TitleTextBox.Text);
                Assert.Equal("原说明", window.DescriptionTextBox.Text);
                Assert.True(LegacyIconMap.TryResolve(icon, out var expected));
                Assert.Same(expected, window.ButtonImage.Source);
                Assert.Equal(icon, window.iconPath);
            }
            finally
            {
                window?.Close();
                using var connection = db.OpenConnection();
                using var command = new SQLiteCommand("DELETE FROM common WHERE ButtonID = @id", connection);
                command.Parameters.AddWithValue("@id", id);
                command.ExecuteNonQuery();
            }
        });
    }

    [Fact]
    public void EditingSequencePreservesTitleAndIconWhenWindowLoads()
    {
        WpfTestHost.Run(() =>
        {
            const int id = 987652;
            const string icon = "/Resources/Images/Actions/action_copy.png";
            var db = new ButtonDatabase();
            Assert.Null(db.GetButtonDataByID(id, "common"));
            var data = new ButtonData { ButtonID = id, ActionType = ActionType.ActionSequence,
                Title = "工作组合", Description = "用途", ImagePath = icon,
                Location = ActionSequenceFormat.Encode([Guid.NewGuid().ToString("N")]) };
            AddActionWindow? window = null;
            try
            {
                db.UpdateAction(data, "common");
                window = new AddActionWindow(id, "common", 0);
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                var grid = Assert.IsType<Grid>(window.FindName("ActionInfoGrid"));
                Assert.IsType<ActionSequenceEditor>(Assert.Single(grid.Children))
                    .RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Equal("工作组合", window.TitleTextBox.Text);
                Assert.Equal("用途", window.DescriptionTextBox.Text);
                Assert.True(LegacyIconMap.TryResolve(icon, out var expected));
                Assert.Same(expected, window.ButtonImage.Source);
                Assert.Equal(icon, window.iconPath);
                window.TitleTextBox.Text = "正在编辑";
                window.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Equal("正在编辑", window.TitleTextBox.Text);
            }
            finally
            {
                window?.Close();
                using var connection = db.OpenConnection();
                using var command = new SQLiteCommand("DELETE FROM common WHERE ButtonID = @id", connection);
                command.Parameters.AddWithValue("@id", id);
                command.ExecuteNonQuery();
            }
        });
    }

    [Theory]
    [InlineData(ActionType.OpenFile, typeof(OpenFileEditor))]
    [InlineData(ActionType.OpenWebsite, typeof(OpenWebsiteEditor))]
    [InlineData(ActionType.ExecuteCommand, typeof(CommandEditor))]
    public void Editing_UsesTheParentSnapshot(ActionType type, Type editorType)
    {
        WpfTestHost.Run(() =>
        {
            const int id = 987651;
            var db = new ButtonDatabase();
            Assert.Null(db.GetButtonDataByID(id, "common"));
            var data = new ButtonData { ButtonID = id, ActionType = type, Title = "原动作",
                Description = "用途", Location = "test", Data1 = "0", Data2 = "False", Data3 = "0" };
            AddActionWindow? window = null;
            try
            {
                db.UpdateAction(data, "common");
                window = new AddActionWindow(id, "common", 0);
                var snapshot = Assert.IsType<ButtonData>(window.InitialActionData);
                var grid = Assert.IsType<Grid>(window.FindName("ActionInfoGrid"));
                var editor = Assert.IsAssignableFrom<UserControl>(Assert.Single(grid.Children));
                Assert.Equal(editorType, editor.GetType());

                // 后续数据库变更不得让子编辑器读取到第二个版本。
                data.Title = "后续修改";
                db.UpdateAction(data, "common");
                editor.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
                Assert.Equal(snapshot.Title, window.TitleTextBox.Text);
                Assert.Equal("原动作", window.TitleTextBox.Text);
                Assert.Equal("用途", window.DescriptionTextBox.Text);
                var input = Assert.IsType<ActionTargetInput>(editor.FindName("TargetInput"));
                Assert.NotNull(input.MenuContent);
                Assert.Equal("test", input.Text);
                input.Text = "updated";
                Assert.Equal("updated", input.Text);
            }
            finally
            {
                window?.Close();
                using var connection = db.OpenConnection();
                using var command = new SQLiteCommand("DELETE FROM common WHERE ButtonID = @id", connection);
                command.Parameters.AddWithValue("@id", id);
                command.ExecuteNonQuery();
            }
        });
    }
}
