using System.Data.Common;

namespace Shortpad.Data.Sqlite;

public static class SchemaVersionStore
{
    public const string TableName = "SchemaVersion";

    public static int? Read(DbConnection connection, DbTransaction? transaction = null)
    {
        using var exists = CreateCommand(connection, transaction,
            "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'SchemaVersion' COLLATE NOCASE;");
        if (exists.ExecuteScalar() is null) return null;
        using var command = CreateCommand(connection, transaction, "SELECT Version FROM SchemaVersion WHERE Id = 1;");
        var result = command.ExecuteScalar();
        return result is null or DBNull ? null : Convert.ToInt32(result);
    }

    public static void Write(DbConnection connection, int version, DbTransaction? transaction = null)
    {
        using (var create = CreateCommand(connection, transaction,
            "CREATE TABLE IF NOT EXISTS SchemaVersion (Id INTEGER PRIMARY KEY CHECK (Id = 1), Version INTEGER NOT NULL);"))
            create.ExecuteNonQuery();

        using var command = CreateCommand(connection, transaction,
            "INSERT OR REPLACE INTO SchemaVersion (Id, Version) VALUES (1, @Version);");
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@Version";
        parameter.Value = version;
        command.Parameters.Add(parameter);
        command.ExecuteNonQuery();
    }

    internal static DbCommand CreateCommand(DbConnection connection, DbTransaction? transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }
}
