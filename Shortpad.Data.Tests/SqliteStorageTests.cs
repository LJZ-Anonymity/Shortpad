using Microsoft.Data.Sqlite;
using Shortpad.Data.Sqlite;
using Xunit;

namespace Shortpad.Data.Tests;

public sealed class SqliteStorageTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "shortpad-data-tests", Guid.NewGuid().ToString("N"));

    public SqliteStorageTests() => Directory.CreateDirectory(folder);

    private SqliteConnection Open(string path)
    {
        var options = new SqliteConnectionStringBuilder { DataSource = path, Pooling = false };
        var connection = new SqliteConnection(options.ToString());
        connection.Open();
        return connection;
    }

    [Fact]
    public void SchemaVersion_RespectsTransaction()
    {
        using var connection = Open(Path.Combine(folder, "schema.db"));
        Assert.Null(SchemaVersionStore.Read(connection));
        using (var transaction = connection.BeginTransaction())
        {
            SchemaVersionStore.Write(connection, 3, transaction);
            Assert.Equal(3, SchemaVersionStore.Read(connection, transaction));
            transaction.Rollback();
        }
        Assert.Null(SchemaVersionStore.Read(connection));
        SchemaVersionStore.Write(connection, 4);
        Assert.Equal(4, SchemaVersionStore.Read(connection));
    }

    [Fact]
    public void Snapshot_IncludesWalAndHandlesSpecialPath()
    {
        using var connection = Open(Path.Combine(folder, "source.db"));
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA journal_mode=WAL;";
            Assert.Equal("wal", command.ExecuteScalar());
        }
        SchemaVersionStore.Write(connection, 7);
        string target = Path.Combine(folder, "copy;'quoted'.db");
        SqliteSnapshot.CopyTo(connection, target);
        using var copy = Open(target);
        Assert.Equal(7, SchemaVersionStore.Read(copy));
    }

    public void Dispose()
    {
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
    }
}
