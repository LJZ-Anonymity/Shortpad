using System.Data.SQLite;
using Shortpad.Contracts.Models;
using Shortpad.Database.Core;
using Shortpad.Services.Mcp;

namespace Shortpad.Database.SettingRepositories;

internal static class McpPolicyRepository
{
    private static SQLiteConnection Open()
    {
        var db = McpSettingsRepository.OpenConnection();
        try
        {
            using var cmd = new SQLiteCommand("""
                CREATE TABLE IF NOT EXISTS McpPolicy (Key TEXT PRIMARY KEY, Value TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS McpActionExclusion (ActionUid TEXT PRIMARY KEY);
                CREATE TABLE IF NOT EXISTS McpManualExclusion (ActionUid TEXT PRIMARY KEY);
                """, db);
            cmd.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    internal static void Initialize(IEnumerable<ActionType> allowed)
    {
        using var db = Open();
        using var marker = new SQLiteCommand("SELECT Value FROM McpPolicy WHERE Key='type-policy-v1'", db);
        if (marker.ExecuteScalar() is null)
        {
            // Preserve the old positive-grant policy for existing enabled types.
            var types = allowed.ToHashSet();
            var grants = McpConsentRepository.Read();
            using var buttons = new ButtonDatabase();
            var denied = LegacyExclusions(buttons.GetAllButtons().Select(x => x.Data), types, grants,
                McpActionConsent.Fingerprint);
            using var tx = db.BeginTransaction();
            foreach (var uid in denied) SetExcluded(db, tx, uid, true);
            using var save = new SQLiteCommand("INSERT INTO McpPolicy VALUES ('type-policy-v1','1')", db, tx);
            save.ExecuteNonQuery();
            tx.Commit();
        }
    }

    internal static IReadOnlyList<string> LegacyExclusions(IEnumerable<ButtonData> actions, HashSet<ActionType> types,
        IReadOnlyDictionary<string, string> grants, Func<ButtonData, string> fingerprint)
    {
        return actions.Where(x => x.ActionType is { } t && types.Contains(t))
            .GroupBy(x => x.ActionUid, StringComparer.Ordinal)
            .Where(g => Guid.TryParseExact(g.Key, "N", out _) &&
                (g.Count() != 1 || !grants.TryGetValue(g.Key, out var old) ||
                 string.IsNullOrEmpty(old) || old != fingerprint(g.First())))
            .Select(g => g.Key).ToArray();
    }

    private static void SetExcluded(SQLiteConnection db, SQLiteTransaction tx, string uid, bool excluded)
    {
        using var cmd = new SQLiteCommand(excluded
            ? "INSERT OR IGNORE INTO McpActionExclusion VALUES (@uid)"
            : "DELETE FROM McpActionExclusion WHERE ActionUid=@uid", db, tx);
        cmd.Parameters.AddWithValue("@uid", uid);
        cmd.ExecuteNonQuery();
    }

    internal static HashSet<string> ReadExclusions()
    {
        using var db = Open();
        using var ready = new SQLiteCommand("SELECT Value FROM McpPolicy WHERE Key='type-policy-v1'", db);
        if ((string?)ready.ExecuteScalar() != "1") throw new InvalidOperationException("MCP 权限迁移尚未完成。");
        using var cmd = new SQLiteCommand("SELECT ActionUid FROM McpActionExclusion", db);
        using var reader = cmd.ExecuteReader();
        var result = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read()) result.Add(reader.GetString(0));
        return result;
    }

    internal static void SetExcluded(string uid, bool excluded)
    {
        if (!Guid.TryParseExact(uid, "N", out _)) throw new ArgumentException("无效的动作身份。");
        using var db = Open();
        using var tx = db.BeginTransaction();
        SetExcluded(db, tx, uid, excluded);
        using var manual = new SQLiteCommand(excluded
            ? "INSERT OR IGNORE INTO McpManualExclusion VALUES (@uid)"
            : "DELETE FROM McpManualExclusion WHERE ActionUid=@uid", db, tx);
        manual.Parameters.AddWithValue("@uid", uid);
        manual.ExecuteNonQuery();
        tx.Commit();
    }

    // Old versions did not distinguish migrated denials from manual exclusions.
    // Call only after the user explicitly enables a type or restores its defaults.
    internal static void ApplyTypeDefault(IEnumerable<ActionType> types, bool includePlugin = false)
    {
        var ordinary = types.Where(t => McpActionConsent.IsSupported(t) && (includePlugin || t != ActionType.LoadPlugin)).ToHashSet();
        using var buttons = new ButtonDatabase();
        var ids = buttons.GetAllButtons().Where(x => x.Data.ActionType is { } t && ordinary.Contains(t))
            .Select(x => x.Data.ActionUid).Where(uid => Guid.TryParseExact(uid, "N", out _)).Distinct().ToArray();
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = new SQLiteCommand("""
            DELETE FROM McpActionExclusion WHERE ActionUid=@uid
            AND NOT EXISTS (SELECT 1 FROM McpManualExclusion WHERE ActionUid=@uid)
            """, db, tx);
        var parameter = cmd.Parameters.Add("@uid", System.Data.DbType.String);
        foreach (var uid in ids) { parameter.Value = uid; cmd.ExecuteNonQuery(); }
        tx.Commit();
    }

    internal static bool ReadFlag(string key)
    {
        using var db = Open();
        using var cmd = new SQLiteCommand("SELECT Value FROM McpPolicy WHERE Key=@key", db);
        cmd.Parameters.AddWithValue("@key", key);
        return (string?)cmd.ExecuteScalar() == "1";
    }

    internal static void WriteFlag(string key, bool value)
        => WriteFlags(new Dictionary<string, bool> { [key] = value });

    internal static void WriteFlags(IReadOnlyDictionary<string, bool> flags)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var cmd = new SQLiteCommand("INSERT OR REPLACE INTO McpPolicy VALUES (@key,@value)", db, tx);
        var key = cmd.Parameters.Add("@key", System.Data.DbType.String);
        var value = cmd.Parameters.Add("@value", System.Data.DbType.String);
        foreach (var flag in flags) { key.Value = flag.Key; value.Value = flag.Value ? "1" : "0"; cmd.ExecuteNonQuery(); }
        tx.Commit();
    }
}
