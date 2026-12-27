using System.Data.SQLite;
using Shortpad.Database.SettingRepositories;
using Xunit;

namespace Shortpad.Tests;

public sealed class UsageTimeRepositoryTests
{
    [Fact]
    public void AddsToCurrentValueWithoutChangingOtherSettings()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        using var command = new SQLiteCommand(
            "CREATE TABLE Convention (ID INTEGER PRIMARY KEY, TotalUsageTime REAL, Other TEXT); " +
            "INSERT INTO Convention VALUES (1, 10, 'keep');", connection);
        command.ExecuteNonQuery();
        ConventionRepository.AddTotalUsageTime(connection, 2.5);
        ConventionRepository.AddTotalUsageTime(connection, 3);
        ConventionRepository.AddTotalUsageTime(connection, double.NaN);
        command.CommandText = "SELECT TotalUsageTime || ':' || Other FROM Convention WHERE ID = 1";
        Assert.Equal("15.5:keep", command.ExecuteScalar());
    }

    [Fact]
    public void MissingRecordFailsInsteadOfLosingIncrement()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        using var command = new SQLiteCommand("CREATE TABLE Convention (ID INTEGER PRIMARY KEY, TotalUsageTime REAL)", connection);
        command.ExecuteNonQuery();
        Assert.Throws<InvalidOperationException>(() => ConventionRepository.AddTotalUsageTime(connection, 1));
    }
}
