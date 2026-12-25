using System.Data.SQLite;
using Shortpad.Services.Mcp;

namespace Shortpad.Database.SettingRepositories;

internal static class McpConsentRepository
{
    private static SQLiteConnection Open()
    {
        var db = McpSettingsRepository.OpenConnection();
        try
        {
            using var create = new SQLiteCommand(
                "CREATE TABLE IF NOT EXISTS McpActionConsent (ActionUid TEXT PRIMARY KEY, Fingerprint TEXT NOT NULL)", db);
            create.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    internal static Dictionary<string, string> Read()
    {
        using var db = Open();
        using var cmd = new SQLiteCommand("SELECT ActionUid, Fingerprint FROM McpActionConsent", db);
        using var reader = cmd.ExecuteReader();
        var grants = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.Read()) grants[reader.GetString(0)] = reader.GetString(1);
        return grants;
    }

    internal static void Set(string uid, string? fingerprint)
    {
        if (!Guid.TryParseExact(uid, "N", out _)) throw new ArgumentException("无效的动作身份");
        using var db = Open();
        using var cmd = new SQLiteCommand(fingerprint == null
            ? "DELETE FROM McpActionConsent WHERE ActionUid = @uid"
            : "INSERT OR REPLACE INTO McpActionConsent (ActionUid, Fingerprint) VALUES (@uid, @fingerprint)", db);
        cmd.Parameters.AddWithValue("@uid", uid);
        if (fingerprint != null) cmd.Parameters.AddWithValue("@fingerprint", fingerprint);
        cmd.ExecuteNonQuery();
    }

    internal static void Clear()
    {
        using var db = Open();
        using var cmd = new SQLiteCommand("DELETE FROM McpActionConsent", db);
        cmd.ExecuteNonQuery();
    }
}
