using System.IO;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.Helpers.Platform;
using Xunit;

namespace Shortpad.Tests;

public sealed class PluginActionInsertionTests
{
    [Fact]
    public void PluginActionsOnlyInsertIntoEmptySlots()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        var db = new ButtonDatabase();
        string table = "pluginadd_" + Guid.NewGuid().ToString("N");
        db.CreateButtonTable(table);
        try
        {
            var first = new ButtonData { ButtonID = 11, Title = "Plugin", Location = "plugin.dll",
                ActionType = ActionType.LoadPlugin };
            Assert.True(db.TryInsertActionIntoEmptySlot(first, table));
            Assert.False(db.TryInsertActionIntoEmptySlot(new ButtonData
                { ButtonID = 11, Title = "Other" }, table));
            Assert.True(db.TryInsertActionIntoEmptySlot(new ButtonData
                { ButtonID = 12, Title = "Plugin", Location = "plugin.dll", ActionType = ActionType.LoadPlugin }, table));
            Assert.Equal("Plugin", db.GetButtonDataByID(11, table).Title);
        }
        finally { db.DeleteButtonTable(table); }
    }
}
