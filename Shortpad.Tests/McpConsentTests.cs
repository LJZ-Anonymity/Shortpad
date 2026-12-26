using System.Data.SQLite;
using System.IO;
using Shortpad.Contracts.Models;
using Shortpad.Database.Upgrade.Versions;
using Shortpad.Services.Mcp;
using Shortpad.Database.Core;
using Shortpad.Database.SettingRepositories;
using Shortpad.Managers;
using Shortpad.Helpers.Platform;
using Shortpad.Mcp;
using Shortpad.Services.Search;
using System.Net;
using Xunit;

namespace Shortpad.Tests;

[Collection(SharedDatabaseCollection.Name)]
public sealed class McpConsentTests
{
    [Fact]
    public void EnablingTypeRestoresLegacyDefaultsButKeepsManualExclusions()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        using var buttons = new ButtonDatabase();
        string table = "typetest_" + Guid.NewGuid().ToString("N");
        string legacy = Guid.NewGuid().ToString("N"), manual = Guid.NewGuid().ToString("N");
        buttons.CreateButtonTable(table);
        try
        {
            using (var db = buttons.OpenConnection())
            using (var cmd = new SQLiteCommand($"INSERT INTO {ButtonDatabase.QuoteIdentifier(table)} (ButtonID, Title, ActionType, ActionUid) VALUES (1,'legacy','OpenWebsite',@a),(2,'manual','OpenWebsite',@b)", db))
            { cmd.Parameters.AddWithValue("@a", legacy); cmd.Parameters.AddWithValue("@b", manual); cmd.ExecuteNonQuery(); }
            McpPolicyRepository.Initialize([]);
            using (var db = McpSettingsRepository.OpenConnection())
            using (var cmd = new SQLiteCommand("INSERT INTO McpActionExclusion VALUES (@uid)", db))
            { cmd.Parameters.AddWithValue("@uid", legacy); cmd.ExecuteNonQuery(); }
            McpPolicyRepository.SetExcluded(manual, true);
            McpPolicyRepository.ApplyTypeDefault([ActionType.OpenWebsite]);
            var excluded = McpPolicyRepository.ReadExclusions();
            Assert.DoesNotContain(legacy, excluded);
            Assert.Contains(manual, excluded);
        }
        finally
        {
            McpPolicyRepository.SetExcluded(legacy, false);
            McpPolicyRepository.SetExcluded(manual, false);
            buttons.DeleteButtonTable(table);
        }
    }
    [Fact]
    public void LegacyMigration_PreservesOnlyMatchingUniqueGrants()
    {
        ButtonData Make(ActionType type) => new() { ActionUid = Guid.NewGuid().ToString("N"), ActionType = type };
        var allowed = Make(ActionType.OpenWebsite);
        var changed = Make(ActionType.OpenWebsite);
        var unknown = Make(ActionType.LoadPlugin);
        var duplicate = Make(ActionType.OpenWebsite);
        var disabled = Make(ActionType.OpenFile);
        var grants = new Dictionary<string, string> {
            [allowed.ActionUid] = "current", [changed.ActionUid] = "old", [duplicate.ActionUid] = "current"
        };
        var denied = McpPolicyRepository.LegacyExclusions([allowed, changed, unknown, duplicate, duplicate, disabled],
            [ActionType.OpenWebsite, ActionType.LoadPlugin], grants, _ => "current");
        Assert.DoesNotContain(allowed.ActionUid, denied);
        Assert.DoesNotContain(disabled.ActionUid, denied);
        Assert.Contains(changed.ActionUid, denied);
        Assert.Contains(unknown.ActionUid, denied);
        Assert.Contains(duplicate.ActionUid, denied);
    }
    [Fact]
    public async Task VerifiedPluginRequiresLocalTypeGrantAndUnchangedPackage()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        using var db = new ButtonDatabase();
        string table = "pluginverifytest_" + Guid.NewGuid().ToString("N");
        db.CreateButtonTable(table);
        try
        {
            string title = "测试插件" + Guid.NewGuid().ToString("N");
            using (var connection = db.OpenConnection())
            using (var cmd = new SQLiteCommand($"INSERT INTO {ButtonDatabase.QuoteIdentifier(table)} (ButtonID, Title, ActionType, Location) VALUES (1, @title, 'LoadPlugin', 'fake.dll')", connection))
            { cmd.Parameters.AddWithValue("@title", title); cmd.ExecuteNonQuery(); }
            WindowsSearchService.InvalidateActions();
            var data = db.GetButtonDataByID(1, table);
            bool type = false, grant = false;
            int calls = 0;
            McpVerifiedPlugin? package = new("fake.dll", "com.shortpad.tests.verified", new string('A', 64));
            var original = package;
            var service = new McpActionService(_ => type, isActionGranted: d => grant &&
                    McpActionConsent.Fingerprint(d, package) == McpActionConsent.Fingerprint(data, original),
                describePlugin: _ => package,
                verifiedDispatch: (_, authorized) => { if (!authorized()) return Task.FromResult(false); calls++; return Task.FromResult(true); });
            using (McpRequestOrigin.Enter(IPAddress.Loopback))
            {
                Assert.Empty(service.Search(title));
                type = true;
                Assert.Empty(service.Search(title));
                grant = true;
                string id = Assert.Single(service.Search(title)).ActionId;
                using (McpRequestOrigin.Enter(IPAddress.Parse("192.0.2.1")))
                {
                    Assert.Empty(service.Search(title));
                    Assert.Equal("stale", (await service.Run(id, default)).Code);
                }
                package = original with { Hash = new string('B', 64) };
                Assert.Equal("stale", (await service.Run(id, default)).Code);
                package = null;
                Assert.Equal("stale", (await service.Run(id, default)).Code);
                package = original;
                grant = false;
                Assert.Equal("forbidden", (await service.Run(id, default)).Code);
                grant = true;
                Assert.Equal("triggered", (await service.Run(id, default)).Status);
                Assert.Equal(1, calls);
            }
        }
        finally { db.DeleteButtonTable(table); }
    }
    [Fact]
    public async Task RealActionService_RequiresCurrentIndividualConsent()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        using var db = new ButtonDatabase();
        string table = "consenttest_" + Guid.NewGuid().ToString("N");
        db.CreateButtonTable(table);
        try
        {
            string title = "测试授权" + Guid.NewGuid().ToString("N");
            using (var connection = db.OpenConnection())
            using (var cmd = new SQLiteCommand($"INSERT INTO {ButtonDatabase.QuoteIdentifier(table)} (ButtonID, Title, ActionType) VALUES (1, @title, 'OpenWebsite')", connection))
            {
                cmd.Parameters.AddWithValue("@title", title);
                cmd.ExecuteNonQuery();
            }
            WindowsSearchService.InvalidateActions();
            var data = db.GetButtonDataByID(1, table);
            var grants = new Dictionary<string, string>();
            int calls = 0;
            var service = new McpActionService(_ => true, isActionGranted: d =>
                grants.TryGetValue(d.ActionUid, out var fingerprint) && fingerprint == McpActionConsent.Fingerprint(d),
                dispatch: (_, _, _) => { calls++; return Task.CompletedTask; });
            Assert.Empty(service.Search(title));
            grants[data.ActionUid] = McpActionConsent.Fingerprint(data);
            string id = Assert.Single(service.Search(title)).ActionId;
            grants.Clear();
            Assert.Equal("forbidden", (await service.Run(id, default)).Code);
            grants[data.ActionUid] = McpActionConsent.Fingerprint(data);
            Assert.Equal("triggered", (await service.Run(id, default)).Status);
            data.Data1 = "changed";
            using (var connection = db.OpenConnection())
            using (var cmd = new SQLiteCommand($"UPDATE {ButtonDatabase.QuoteIdentifier(table)} SET Data1 = 'changed' WHERE ButtonID = 1", connection))
                cmd.ExecuteNonQuery();
            Assert.Equal("stale", (await service.Run(id, default)).Code);
            // Direct SQL bypasses the normal action-edit invalidation path.
            WindowsSearchService.InvalidateActions();
            Assert.Empty(service.Search(title));
            Assert.Equal(1, calls);
        }
        finally { db.DeleteButtonTable(table); }
    }

    [Fact]
    public async Task PluginAndOtherBlockedTypesCannotBeGrantedOrDispatched()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        using var db = new ButtonDatabase();
        string table = "plugindenytest_" + Guid.NewGuid().ToString("N");
        db.CreateButtonTable(table);
        try
        {
            string title = "测试禁止插件" + Guid.NewGuid().ToString("N");
            using (var connection = db.OpenConnection())
            using (var cmd = new SQLiteCommand($"INSERT INTO {ButtonDatabase.QuoteIdentifier(table)} (ButtonID, Title, ActionType, Location) VALUES (1, @title, 'LoadPlugin', 'missing.dll')", connection))
            {
                cmd.Parameters.AddWithValue("@title", title);
                cmd.ExecuteNonQuery();
            }
            int dispatched = 0;
            var service = new McpActionService(_ => true, isActionGranted: _ => true,
                dispatch: (_, _, _) => { dispatched++; return Task.CompletedTask; });
            Assert.True(McpActionService.IsBlockedActionType(ActionType.LoadPlugin));
            Assert.True(McpActionService.IsBlockedActionType(ActionType.OpenActionPage));
            Assert.True(McpActionConsent.IsSupported(ActionType.LoadPlugin));
            Assert.Empty(service.Search(title));
            Assert.Equal("invalid_id", (await service.Run("fabricated", default)).Code);
            Assert.Equal(0, dispatched);
        }
        finally { db.DeleteButtonTable(table); }
    }

    [Fact]
    public void Migration_AssignsDistinctIdsAndIsRepeatable()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".db");
        string connectionString = "Data Source=" + path + ";Pooling=False";
        SQLiteConnection Open() { var db = new SQLiteConnection(connectionString); db.Open(); return db; }
        try
        {
            using (var db = Open())
            using (var cmd = new SQLiteCommand("CREATE TABLE common (ButtonID INTEGER PRIMARY KEY, Title TEXT); INSERT INTO common VALUES (1,'a'),(2,'b');", db))
                cmd.ExecuteNonQuery();
            UpgradeSchema_3_to_4.Migrate(Open, ["common"]);
            string[] Read()
            {
                using var db = Open();
                using var cmd = new SQLiteCommand("SELECT ActionUid FROM common ORDER BY ButtonID", db);
                using var reader = cmd.ExecuteReader();
                var result = new List<string>();
                while (reader.Read()) result.Add(reader.GetString(0));
                return result.ToArray();
            }
            var ids = Read();
            Assert.Equal(2, ids.Distinct().Count());
            Assert.All(ids, id => Assert.True(Guid.TryParseExact(id, "N", out _)));
            UpgradeSchema_3_to_4.Migrate(Open, ["common"]);
            Assert.Equal(ids, Read());
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void TypePolicy_ExclusionWinsAndPluginStillRequiresFingerprint()
    {
        var data = new ButtonData { ActionUid = Guid.NewGuid().ToString("N"), Title = "test", ActionType = ActionType.OpenWebsite, Data1 = "a" };
        McpRuntimeState.SetAllowed([ActionType.OpenWebsite]);
        McpRuntimeState.SetGrants(new());
        McpRuntimeState.SetPolicy([]);
        try
        {
            Assert.True(McpRuntimeState.IsAllowed(data));
            McpRuntimeState.SetPolicy([data.ActionUid]);
            Assert.False(McpRuntimeState.IsAllowed(data));
            McpRuntimeState.SetPolicy([]);
            McpRuntimeState.SetGrants(new() { [data.ActionUid] = McpActionConsent.Fingerprint(data) });
            Assert.True(McpRuntimeState.IsAllowed(data));
            data.ButtonID++;
            data.UsedTimes++;
            Assert.True(McpRuntimeState.IsAllowed(data));
            data.Data1 = "b";
            Assert.True(McpRuntimeState.IsAllowed(data));
            data.Data1 = "a";
            data.ActionUid = Guid.NewGuid().ToString("N");
            Assert.True(McpRuntimeState.IsAllowed(data));
            McpRuntimeState.SetAllowed([]);
            Assert.False(McpRuntimeState.IsAllowed(data));
            McpRuntimeState.SetAllowed([ActionType.LoadPlugin]);
            data.ActionType = ActionType.LoadPlugin;
            Assert.False(McpRuntimeState.IsAllowed(data));
        }
        finally { McpRuntimeState.SetGrants(new()); McpRuntimeState.SetAllowed([]); McpRuntimeState.DisablePolicy(); }
    }
}
