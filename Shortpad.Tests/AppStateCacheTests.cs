using System.Data.SQLite;
using Shortpad.Database.SettingRepositories;
using Shortpad.Managers;
using Xunit;

namespace Shortpad.Tests;

[Collection(SharedDatabaseCollection.Name)]
public sealed class AppStateCacheTests
{
    [Fact]
    public void MemoryOptimizationKeepsLoadedInputRules()
    {
        TestEnvironment.EnsureSettingsDatabase();
        using var connection = ConventionRepository.OpenConnection();
        using var command = new SQLiteCommand("SELECT EnableMemoryOptimization FROM Convention WHERE ID = 1", connection);
        long original = Convert.ToInt64(command.ExecuteScalar());
        try
        {
            command.CommandText = "UPDATE Convention SET EnableMemoryOptimization = 1 WHERE ID = 1";
            command.ExecuteNonQuery();
            AppStateManager.LoadSettings();
            // The hook must not need a database read on its next rule check.
            var field = typeof(AppStateManager).GetField("_blacklistRules", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.NotNull(field?.GetValue(null));
            Assert.Same(field!.GetValue(null), AppStateManager.BlacklistRules);
        }
        finally
        {
            command.CommandText = "UPDATE Convention SET EnableMemoryOptimization = @value WHERE ID = 1";
            command.Parameters.AddWithValue("@value", original);
            command.ExecuteNonQuery();
            AppStateManager.LoadSettings();
        }
    }
}
