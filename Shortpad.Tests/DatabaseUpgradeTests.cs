using Shortpad.Data.Sqlite;
using Shortpad.Database.Upgrade;
using System.Data.SQLite;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 数据库升级的安全网测试：快照必须包含 WAL 中的数据，回滚必须真正还原。
/// 全部在临时目录进行，不触碰用户数据。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public sealed class DatabaseUpgradeTests : IDisposable
{
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(), "shortpad-tests", Guid.NewGuid().ToString("N"));

    public DatabaseUpgradeTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        SQLiteConnection.ClearAllPools();
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    [Fact]
    public void ConsistentCopy_SupportsSemicolonsInPaths()
    {
        string source = Path.Combine(_folder, "source;data.db");
        string target = Path.Combine(_folder, "copy;data.db");
        var options = new SQLiteConnectionStringBuilder { DataSource = source, Pooling = false };
        using (var connection = new SQLiteConnection(options.ConnectionString))
        {
            connection.Open();
            Execute(connection, "CREATE TABLE Items(Id INTEGER PRIMARY KEY, Name TEXT);");
            Execute(connection, "INSERT INTO Items(Name) VALUES ('keep-me');");
        }

        DatabaseSnapshot.CreateConsistentCopy(source, target);
        options.DataSource = target;
        using var copy = new SQLiteConnection(options.ConnectionString);
        copy.Open();
        using var count = new SQLiteCommand("SELECT COUNT(*) FROM Items", copy);
        Assert.Equal(1L, count.ExecuteScalar());
    }

    [Fact]
    public void Snapshot_IncludesDataStillInWal()
    {
        // 显式启用 WAL 并保留连接，让最后一条写入停留在 -wal 文件里
        string dbPath = Path.Combine(_folder, "Setting.db");
        using var connection = new SQLiteConnection($"Data Source={dbPath};Pooling=false;Journal Mode=Wal;");
        connection.Open();
        Execute(connection, "CREATE TABLE Items(Id INTEGER PRIMARY KEY, Name TEXT);");
        Execute(connection, "INSERT INTO Items(Name) VALUES ('keep-me');");

        using (var check = new SQLiteConnection($"Data Source={dbPath};Pooling=false;Journal Mode=Wal;"))
        {
            check.Open();
            using var pragma = new SQLiteCommand("PRAGMA journal_mode;", check);
            Assert.Equal("wal", Convert.ToString(pragma.ExecuteScalar())?.ToLowerInvariant());
        }

        var snapshot = DatabaseSnapshot.Create(_folder, new[] { "Setting.db" }, DateTime.Now);

        // 关键点：快照内容与源库一致，而不是直接复制可能缺少 WAL 数据的主文件
        Assert.Equal(CountRows(dbPath), CountRows(Path.Combine(snapshot.Folder, "Setting.db")));
        snapshot.Delete();
    }

    [Fact]
    public void Snapshot_SkipsFilesThatDoNotExist()
    {
        CreateDatabase("Setting.db", "a");

        var snapshot = DatabaseSnapshot.Create(_folder, new[] { "Setting.db", "Button.db" }, DateTime.Now);

        Assert.Single(snapshot.Files);
        snapshot.Delete();
    }

    [Fact]
    public void SnapshotsWithSameTimestampDoNotOverwriteEachOther()
    {
        CreateDatabase("Setting.db", "keep-me");
        var timestamp = DateTime.Now;
        var first = DatabaseSnapshot.Create(_folder, new[] { "Setting.db" }, timestamp);
        var second = DatabaseSnapshot.Create(_folder, new[] { "Setting.db" }, timestamp);
        Assert.NotEqual(first.Folder, second.Folder);
        second.Delete();
        Assert.True(File.Exists(Path.Combine(first.Folder, "Setting.db")));
        first.Delete();
    }

    [Fact]
    public void Snapshot_FailsAndCleansUp_WhenDatabaseIsNotReadable()
    {
        File.WriteAllText(Path.Combine(_folder, "Setting.db"), "not a database");
        SQLiteConnection.ClearAllPools();

        Assert.ThrowsAny<SQLiteException>(() =>
            DatabaseSnapshot.Create(_folder, new[] { "Setting.db" }, DateTime.Now));

        Assert.Empty(Directory.GetDirectories(_folder, "snapshot-*"));
    }

    [Fact]
    public void Restore_ReportsMissingSnapshotFile()
    {
        CreateDatabase("Setting.db", "keep-me");
        var snapshot = DatabaseSnapshot.Create(_folder, new[] { "Setting.db" }, DateTime.Now);
        File.Delete(Path.Combine(snapshot.Folder, "Setting.db"));
        Assert.False(snapshot.Restore());
        snapshot.Delete();
    }

    [Fact]
    public void Restore_DoesNotOverwriteDatabaseWhenSidecarIsLocked()
    {
        if (!OperatingSystem.IsWindows()) return;
        string dbPath = CreateDatabase("Setting.db", "keep-me");
        var snapshot = DatabaseSnapshot.Create(_folder, new[] { "Setting.db" }, DateTime.Now);
        using (var connection = Open(dbPath)) Execute(connection, "DELETE FROM Items;");
        SQLiteConnection.ClearAllPools();
        using (var locked = new FileStream(dbPath + "-wal", FileMode.Create, FileAccess.Write, FileShare.None))
            Assert.False(snapshot.Restore());
        File.Delete(dbPath + "-wal");
        Assert.Equal(0, CountRows(dbPath));
        snapshot.Delete();
    }

    [Fact]
    public void Restore_BringsBackRowsAndDropsStaleWal()
    {
        string dbPath = CreateDatabase("Setting.db", "keep-me");
        var snapshot = DatabaseSnapshot.Create(_folder, new[] { "Setting.db" }, DateTime.Now);

        using (var connection = Open(dbPath))
        {
            Execute(connection, "DELETE FROM Items;");
        }
        Assert.Equal(0, CountRows(dbPath));

        Assert.True(snapshot.Restore());

        Assert.Equal(1, CountRows(dbPath));
        Assert.False(File.Exists(dbPath + "-wal")); // 旧 WAL 必须清掉，否则会覆盖已恢复数据
        snapshot.Delete();
    }

    [Fact]
    public void Ledger_DetectsHalfFinishedUpgrade()
    {
        CreateVersioned("Setting.db", 2);
        CreateVersioned("Button.db", 1);
        CreateVersioned("ActionPage.db", null);

        var versions = SchemaVersionLedger.ReadVersions(_folder);

        Assert.Equal(new[] { 2, 1, 1 }, versions);
        Assert.True(versions.Min() < 2 && versions.Max() >= 2);
    }

    [Fact]
    public void Ledger_AlignsEveryDatabaseToOneVersion()
    {
        CreateVersioned("Setting.db", 2);
        CreateVersioned("Button.db", 1);
        CreateVersioned("ActionPage.db", null);

        SchemaVersionLedger.AlignRecords(_folder, 2);

        Assert.Equal(new[] { 2, 2, 2 }, SchemaVersionLedger.ReadVersions(_folder));
    }

    [Fact]
    public void ConnectionString_PreservesSemicolonInPath()
    {
        string folder = Path.Combine(_folder, "semi;colon");
        var connection = new SQLiteConnectionStringBuilder(Shortpad.Database.Core.DatabaseHelper.GetConnectionString(folder, "Setting.db"));
        Assert.Equal(Path.Combine(folder, "Setting.db"), connection.DataSource);
    }

    [Fact]
    public void Ledger_ReportsCorruptDatabaseInsteadOfSkippingIt()
    {
        CreateVersioned("Setting.db", 4);
        File.WriteAllText(Path.Combine(_folder, "Button.db"), "not a database");
        Assert.ThrowsAny<SQLiteException>(() => SchemaVersionLedger.ReadVersions(_folder));
        Assert.ThrowsAny<SQLiteException>(() => SchemaVersionLedger.AlignRecords(_folder, 4));
    }

    [Fact]
    public void Ledger_SkipsMissingDatabases()
    {
        CreateVersioned("Setting.db", 2);

        Assert.Equal(new[] { 2 }, SchemaVersionLedger.ReadVersions(_folder));
    }

    [Fact]
    public void Ledger_DoesNotDowngradeNewerDatabase()
    {
        CreateVersioned("Setting.db", 4);
        CreateVersioned("Button.db", 2);

        SchemaVersionLedger.AlignRecords(_folder, 3);

        Assert.Equal(new[] { 4, 3 }, SchemaVersionLedger.ReadVersions(_folder));
    }

    private string CreateDatabase(string fileName, string row)
    {
        string path = Path.Combine(_folder, fileName);
        using var connection = Open(path, create: true);
        Execute(connection, "CREATE TABLE Items(Id INTEGER PRIMARY KEY, Name TEXT);");
        Execute(connection, $"INSERT INTO Items(Name) VALUES ('{row}');");
        return path;
    }

    private void CreateVersioned(string fileName, int? version)
    {
        using var connection = Open(Path.Combine(_folder, fileName), create: true);
        Execute(connection, "CREATE TABLE Marker(Id INTEGER PRIMARY KEY);");
        if (version is int value) SchemaVersionStore.Write(connection, value);
    }

    private static SQLiteConnection Open(string path, bool create = false)
    {
        if (create) SQLiteConnection.CreateFile(path);
        var connection = new SQLiteConnection($"Data Source={path};Pooling=false;");
        connection.Open();
        return connection;
    }

    private static void Execute(SQLiteConnection connection, string sql)
    {
        using var command = new SQLiteCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    private static int CountRows(string path)
    {
        using var connection = new SQLiteConnection($"Data Source={path};Pooling=false;");
        connection.Open();
        using var command = new SQLiteCommand("SELECT COUNT(1) FROM Items;", connection);
        return Convert.ToInt32(command.ExecuteScalar());
    }
}
