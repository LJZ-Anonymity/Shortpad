using System.Data.Common;

namespace Shortpad.Data.Sqlite;

public static class SqliteSnapshot
{
    // 使用已打开的连接，包含尚未写回主文件的 WAL 数据。
    public static void CopyTo(DbConnection connection, string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        using var command = SchemaVersionStore.CreateCommand(connection, null, "VACUUM INTO @target;");
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@target";
        parameter.Value = target;
        command.Parameters.Add(parameter);
        command.ExecuteNonQuery();
    }
}
