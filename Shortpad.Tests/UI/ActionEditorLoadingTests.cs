using System.Data.SQLite;
using System.Windows;
using System.Windows.Controls;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.Views.Actions.Editors;
using Shortpad.Windows.AddWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(SharedDatabaseCollection.Name)]
public sealed class ActionEditorLoadingTests
{
    [Theory]
    [InlineData(ActionType.OpenFile, typeof(OpenFileEditor))]
    [InlineData(ActionType.OpenWebsite, typeof(OpenWebsiteEditor))]
    [InlineData(ActionType.ExecuteCommand, typeof(CommandEditor))]
    public void Editing_UsesTheParentSnapshot(ActionType type, Type editorType)
    {
        WpfTestHost.Run(() =>
        {
            const int id = 987651;
            using var db = new ButtonDatabase();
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

                // A later database change must not cause the child to read a second version.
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
