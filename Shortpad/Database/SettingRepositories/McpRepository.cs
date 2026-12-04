using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;
using Shortpad.Database.Core;
using System.Data.SQLite;

namespace Shortpad.Database.SettingRepositories
{
    public static class McpSettingsRepository
    {
        public static SQLiteConnection OpenConnection() => DatabaseHelper.OpenConnection("Setting.db");

        public static void EnsureInitialized()
        {
            using var connection = OpenConnection();
            using var cmd = new SQLiteCommand(SQLStatements.CreateTable, connection);
            cmd.ExecuteNonQuery();

            using var checkCmd = new SQLiteCommand("SELECT COUNT(1) FROM McpSettings WHERE Id = 1;", connection);
            var count = Convert.ToInt32(checkCmd.ExecuteScalar());
            if (count == 0)
            {
                InsertDefault(connection);
            }
        }

        private static void InsertDefault(SQLiteConnection connection)
        {
            var defaultRecord = new McpSettingsRecord();
            using var cmd = new SQLiteCommand(SQLStatements.InsertDefault, connection);
            cmd.Parameters.AddWithValue("@IsEnabled", defaultRecord.IsEnabled);
            cmd.Parameters.AddWithValue("@Port", defaultRecord.Port);
            cmd.Parameters.AddWithValue("@AllowLanAccess", defaultRecord.AllowLanAccess);
            cmd.Parameters.AddWithValue("@AccessToken", defaultRecord.AccessToken);
            cmd.Parameters.AddWithValue("@RateLimitPerMinute", defaultRecord.RateLimitPerMinute);
            cmd.Parameters.AddWithValue("@AllowedActionTypes", SerializeActionTypes(defaultRecord.AllowedActionTypes));
            cmd.ExecuteNonQuery();
        }

        public static McpSettingsRecord GetSettings()
        {
            EnsureInitialized();
            using var connection = OpenConnection();
            using var cmd = new SQLiteCommand(SQLStatements.SelectById, connection);
            using var reader = cmd.ExecuteReader();

            if (!reader.Read())
                return new McpSettingsRecord();

            return new McpSettingsRecord
            {
                Id = reader.IsDBNull(0) ? 1 : reader.GetInt32(0),
                IsEnabled = !reader.IsDBNull(1) && reader.GetBoolean(1),
                Port = reader.IsDBNull(2) ? 37125 : reader.GetInt32(2),
                AllowLanAccess = !reader.IsDBNull(3) && reader.GetBoolean(3),
                AccessToken = reader.IsDBNull(4) ? string.Empty : reader.GetString(4),
                RateLimitPerMinute = reader.IsDBNull(5) ? 60 : reader.GetInt32(5),
                AllowedActionTypes = DeserializeActionTypes(reader.IsDBNull(6) ? null : reader.GetString(6))
            };
        }

        public static void SaveSettings(McpSettingsRecord record)
        {
            EnsureInitialized();
            using var connection = OpenConnection();
            using var tx = connection.BeginTransaction();
            using var cmd = new SQLiteCommand(SQLStatements.UpdateById, connection, tx);

            cmd.Parameters.AddWithValue("@IsEnabled", record.IsEnabled);
            cmd.Parameters.AddWithValue("@Port", record.Port);
            cmd.Parameters.AddWithValue("@AllowLanAccess", record.AllowLanAccess);
            cmd.Parameters.AddWithValue("@AccessToken", record.AccessToken ?? string.Empty);
            cmd.Parameters.AddWithValue("@RateLimitPerMinute", record.RateLimitPerMinute);
            cmd.Parameters.AddWithValue("@AllowedActionTypes", SerializeActionTypes(record.AllowedActionTypes));

            cmd.ExecuteNonQuery();
            tx.Commit();
        }

        private static string SerializeActionTypes(IEnumerable<ActionType>? types)
        {
            if (types is null) return string.Empty;
            return string.Join(",", types.Select(t => t.ToString()));
        }

        private static HashSet<ActionType> DeserializeActionTypes(string? raw)
        {
            var result = new HashSet<ActionType>();
            if (string.IsNullOrWhiteSpace(raw)) return result;

            foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (Enum.TryParse<ActionType>(part, ignoreCase: true, out var parsed))
                {
                    result.Add(parsed);
                }
            }

            return result;
        }

        private static class SQLStatements
        {
            public const string CreateTable = @"
                CREATE TABLE IF NOT EXISTS McpSettings
                (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    IsEnabled BOOLEAN NOT NULL,
                    Port INTEGER NOT NULL,
                    AllowLanAccess BOOLEAN NOT NULL,
                    AccessToken TEXT NOT NULL,
                    RateLimitPerMinute INTEGER NOT NULL,
                    AllowedActionTypes TEXT NOT NULL
                );";

            public const string InsertDefault = @"
                INSERT INTO McpSettings
                    (IsEnabled, Port, AllowLanAccess, AccessToken, RateLimitPerMinute, AllowedActionTypes)
                VALUES
                    (@IsEnabled, @Port, @AllowLanAccess, @AccessToken, @RateLimitPerMinute, @AllowedActionTypes);";

            public const string SelectById = @"
                SELECT Id, IsEnabled, Port, AllowLanAccess, AccessToken, RateLimitPerMinute, AllowedActionTypes
                FROM McpSettings
                WHERE Id = 1;";

            public const string UpdateById = @"
                UPDATE McpSettings SET
                    IsEnabled = @IsEnabled,
                    Port = @Port,
                    AllowLanAccess = @AllowLanAccess,
                    AccessToken = @AccessToken,
                    RateLimitPerMinute = @RateLimitPerMinute,
                    AllowedActionTypes = @AllowedActionTypes
                WHERE Id = 1;";
        }
    }
}