using System.Data.SQLite;
using Shortpad.Database.SettingRepositories;
using Shortpad.Models.Settings;
using Xunit;

namespace Shortpad.Tests;

public sealed class SettingsTransactionTests
{
    [Fact]
    public void RepositoryUpdates_RollBackTogetherWhenTransactionIsNotCommitted()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:;Version=3;");
        connection.Open();
        using (var setup = new SQLiteCommand("CREATE TABLE Convention (ID INTEGER PRIMARY KEY, PanelTitle TEXT);" +
            "INSERT INTO Convention VALUES (1, 'before');" +
            "CREATE TABLE BlacklistSetting (ID INTEGER PRIMARY KEY, DisableOnFullScreen INTEGER, ApplyToExtendedHotkey INTEGER);" +
            "INSERT INTO BlacklistSetting VALUES (1, 0, 0);", connection)) setup.ExecuteNonQuery();

        using (var transaction = connection.BeginTransaction())
        {
            ConventionRepository.UpdatePanelTitle(connection, transaction, "after");
            BlacklistRepository.UpdateSetting(connection, transaction,
                new BlacklistSetting { DisableOnFullScreen = true, ApplyToExtendedHotkey = true });
            using var pending = new SQLiteCommand("SELECT PanelTitle || ':' || DisableOnFullScreen || ':' || ApplyToExtendedHotkey FROM Convention, BlacklistSetting;", connection, transaction);
            Assert.Equal("after:1:1", pending.ExecuteScalar());
            transaction.Rollback();
        }
        using var read = new SQLiteCommand("SELECT PanelTitle || ':' || DisableOnFullScreen || ':' || ApplyToExtendedHotkey FROM Convention, BlacklistSetting;", connection);
        Assert.Equal("before:0:0", read.ExecuteScalar());
    }
}
