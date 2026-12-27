using System.IO.Compression;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Shortpad.Managers;
using System.Data.SQLite;
using Xunit;

namespace Shortpad.Tests;

public sealed class ConfigArchiveTests : IDisposable
{
    private readonly List<string> _roots = new();

    [Fact]
    public void RestoringDoesNotDeleteUnrelatedRecoveryData()
    {
        string source = CreateDataRoot("source", "新配置");
        string target = CreateDataRoot("target", "旧配置");
        string archive = Path.Combine(GetTestRoot("archives"), "preserve.spbackup");
        ConfigArchiveService.Export(archive, source, "test");
        string recovery = Path.Combine(target, ".pending-restore", "rollback-existing");
        Directory.CreateDirectory(recovery);
        string sentinel = Path.Combine(recovery, "original.txt");
        File.WriteAllText(sentinel, "recover me");
        var earlier = ConfigArchiveService.PrepareImport(archive, target);
        ConfigArchiveService.PersistPendingImport(earlier);
        var later = ConfigArchiveService.PrepareImport(archive, target);
        ConfigArchiveService.PersistPendingImport(later);
        Assert.True(Directory.Exists(earlier.StagingDirectory));
        Assert.True(ConfigArchiveService.ApplyPendingRestoreIfAny(target));
        Assert.Equal("recover me", File.ReadAllText(sentinel));
        Assert.True(Directory.Exists(earlier.StagingDirectory));
        ConfigArchiveService.DiscardPendingImport(earlier);
    }

    [Fact]
    public void ExportImport_RestoresFilesAndRewritesDataRoot()
    {
        string source = CreateDataRoot("source", "新配置");
        string target = CreateDataRoot("target", "旧配置");
        Directory.CreateDirectory(Path.Combine(source, "PluginSettings"));
        Directory.CreateDirectory(Path.Combine(target, "PluginSettings"));
        File.WriteAllText(Path.Combine(source, "PluginSettings", "disabled.json"), "[\"one.dll\"]");
        File.WriteAllText(Path.Combine(target, "PluginSettings", "disabled.json"), "[\"two.dll\"]");
        File.Delete(Path.Combine(source, "Images", "only-old.txt"));
        string archive = Path.Combine(GetTestRoot("archives"), "backup.spbackup");

        var exported = ConfigArchiveService.Export(archive, source, "2.3.0-test");
        Assert.Equal(ConfigArchiveService.FormatName, exported.Format);
        Assert.Equal(ConfigArchiveService.CurrentFormatVersion, exported.FormatVersion);
        Assert.Contains(exported.Files, file => file.Path == "Database/ActionPage.db");
        Assert.Contains(exported.Files, file => file.Path == "Database/Button.db");
        Assert.Contains(exported.Files, file => file.Path == "Database/Setting.db");
        Assert.Contains(exported.Files, file => file.Path == "Images/logo.png");
        Assert.Contains(exported.Files, file => file.Path == "ExtensionData/sample/config.json");
        Assert.Contains(exported.Files, file => file.Path == "PluginSettings/disabled.json");

        using (var zip = ZipFile.OpenRead(archive))
        {
            var entries = zip.Entries.Select(entry => entry.FullName).ToList();
            Assert.Contains("manifest.json", entries);
            Assert.DoesNotContain(entries, entry => entry.StartsWith("Database/Backups/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(entries, entry => entry.StartsWith("logs/", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(entries, entry => entry.StartsWith("TempData/", StringComparison.OrdinalIgnoreCase));
        }

        var pending = ConfigArchiveService.PrepareImport(archive, target);
        try
        {
            Assert.Equal("2.3.0-test", pending.Manifest.AppVersion);
            Assert.Equal("旧配置", File.ReadAllText(Path.Combine(target, "Images", "only-old.txt")));
            Assert.Equal("旧配置", ReadButtonTitle(target));

            ConfigArchiveService.PersistPendingImport(pending);
            pending = null!;
            Assert.True(File.Exists(Path.Combine(target, ".pending-restore", "pending.json")));
            Assert.True(ConfigArchiveService.ApplyPendingRestoreIfAny(target));

            Assert.Equal("新配置", File.ReadAllText(Path.Combine(target, "Images", "logo.png")));
            Assert.Equal("{\"enabled\":true}", File.ReadAllText(Path.Combine(target, "ExtensionData", "sample", "config.json")));
            Assert.Equal("[\"one.dll\"]", File.ReadAllText(Path.Combine(target, "PluginSettings", "disabled.json")));
            Assert.False(File.Exists(Path.Combine(target, "Images", "only-old.txt")));
            Assert.True(File.Exists(Path.Combine(target, "logs", "old.log")));
            Assert.False(File.Exists(Path.Combine(target, "Database", "old-marker.txt")));
            Assert.False(Directory.Exists(Path.Combine(target, ".pending-restore")));

            Assert.Equal("新配置", ReadButtonTitle(target));
            Assert.Equal(Path.Combine(target, "Images", "local.png"), ReadScalar(target, "Button.db",
                "SELECT ImagePath FROM \"scene1\" WHERE ButtonID = 1;"));
            Assert.Equal(Path.Combine(target, "Images", "scene.png"), ReadScalar(target, "ActionPage.db",
                "SELECT SceneIconPath FROM Scenes WHERE SceneTag = 'scene1';"));
            Assert.Equal(Path.Combine(target, "Images", "background.png"), ReadScalar(target, "Setting.db",
                "SELECT BackgroundImagePath FROM Appearance WHERE Id = 1;"));
            Assert.Equal(Path.Combine(target, "Images", "tray-running.png"), ReadScalar(target, "Setting.db",
                "SELECT TrayIconPathRunning FROM Convention WHERE ID = 1;"));
            Assert.Equal(Path.Combine(target, "Images", "tray-paused.png"), ReadScalar(target, "Setting.db",
                "SELECT TrayIconPathPaused FROM Convention WHERE ID = 1;"));
            Assert.DoesNotContain(source, ReadScalar(target, "Button.db",
                "SELECT ImagePath FROM \"scene1\" WHERE ButtonID = 1;"));
        }
        finally
        {
            if (pending != null) ConfigArchiveService.DiscardPendingImport(pending);
        }
    }

    [Fact]
    public void PrepareImport_RejectsWrongFormatVersion()
    {
        string source = CreateDataRoot("source", "新配置");
        string archive = Path.Combine(GetTestRoot("archives"), "wrong-version.spbackup");
        ConfigArchiveService.Export(archive, source, "2.3.0-test");
        UpdateManifest(archive, manifest => manifest["formatVersion"] = ConfigArchiveService.CurrentFormatVersion + 1);

        Assert.Throws<InvalidDataException>(() =>
            ConfigArchiveService.PrepareImport(archive, GetTestRoot("target")));
    }

    [Fact]
    public void PrepareImport_RejectsTamperedFile()
    {
        string source = CreateDataRoot("source", "新配置");
        string archive = Path.Combine(GetTestRoot("archives"), "tampered.spbackup");
        ConfigArchiveService.Export(archive, source, "2.3.0-test");

        using (var stream = new FileStream(archive, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update))
        {
            var entry = Assert.Single(zip.Entries, item => item.FullName == "Images/logo.png");
            entry.Delete();
            var replacement = zip.CreateEntry("Images/logo.png");
            using var writer = replacement.Open();
            writer.Write(Encoding.UTF8.GetBytes("篡改后的内容"));
        }

        Assert.Throws<InvalidDataException>(() =>
            ConfigArchiveService.PrepareImport(archive, GetTestRoot("target")));
    }

    [Fact]
    public void PrepareImport_RejectsEntrySizeMismatch()
    {
        string source = CreateDataRoot("source", "新配置");
        string archive = Path.Combine(GetTestRoot("archives"), "size-mismatch.spbackup");
        ConfigArchiveService.Export(archive, source, "2.3.0-test");
        UpdateManifest(archive, manifest =>
        {
            var files = Assert.IsType<JsonArray>(manifest["files"]);
            var image = files.Single(file => (string?)file!["path"] == "Images/logo.png");
            image!["size"] = 0;
        });
        Assert.Throws<InvalidDataException>(() => ConfigArchiveService.PrepareImport(archive, GetTestRoot("target")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void CopyExactEntry_NeverWritesBeyondDeclaredSize(int size)
    {
        using var input = new MemoryStream(new byte[] { 1, 2, 3 });
        using var output = new MemoryStream();
        Assert.Throws<InvalidDataException>(() => ConfigArchiveService.CopyExactEntry(input, output, size));
        Assert.Equal(size, output.Length);
    }

    [Fact]
    public void PrepareImport_RejectsPathTraversal()
    {
        string source = CreateDataRoot("source", "新配置");
        string archive = Path.Combine(GetTestRoot("archives"), "traversal.spbackup");
        ConfigArchiveService.Export(archive, source, "2.3.0-test");
        UpdateManifest(archive, manifest =>
        {
            var files = Assert.IsType<JsonArray>(manifest["files"]);
            files[0]!["path"] = "../outside.txt";
        });

        Assert.Throws<InvalidDataException>(() =>
            ConfigArchiveService.PrepareImport(archive, GetTestRoot("target")));
        Assert.False(File.Exists(Path.Combine(GetTestRoot("archives"), "..", "outside.txt")));
    }

    [Fact]
    public void ApplyPendingRestore_RollsBackWhenTargetDirectoryCannotBeReplaced()
    {
        string source = CreateDataRoot("source", "新配置");
        string target = CreateDataRoot("target", "旧配置");
        string archive = Path.Combine(GetTestRoot("archives"), "rollback.spbackup");
        ConfigArchiveService.Export(archive, source, "2.3.0-test");

        string imagesPath = Path.Combine(target, "Images");
        Directory.Delete(imagesPath, recursive: true);
        File.WriteAllText(imagesPath, "冲突文件");
        var pending = ConfigArchiveService.PrepareImport(archive, target);
        ConfigArchiveService.PersistPendingImport(pending);

        Assert.False(ConfigArchiveService.ApplyPendingRestoreIfAny(target));
        Assert.Equal("旧配置", File.ReadAllText(Path.Combine(target, "Database", "old-marker.txt")));
        Assert.Equal("旧配置", ReadButtonTitle(target));
        Assert.Equal("冲突文件", File.ReadAllText(imagesPath));
        Assert.False(Directory.Exists(Path.Combine(target, ".pending-restore")));
    }

    private string CreateDataRoot(string name, string content)
    {
        string root = GetTestRoot(name);
        string databaseDir = Path.Combine(root, "Database");
        Directory.CreateDirectory(databaseDir);
        Directory.CreateDirectory(Path.Combine(root, "Images"));
        Directory.CreateDirectory(Path.Combine(root, "ExtensionData", "sample"));
        Directory.CreateDirectory(Path.Combine(root, "logs"));
        Directory.CreateDirectory(Path.Combine(root, "TempData"));
        Directory.CreateDirectory(Path.Combine(databaseDir, "Backups"));

        File.WriteAllText(Path.Combine(root, "Images", "logo.png"), content);
        File.WriteAllText(Path.Combine(root, "Images", "local.png"), content);
        File.WriteAllText(Path.Combine(root, "Images", "scene.png"), content);
        File.WriteAllText(Path.Combine(root, "Images", "background.png"), content);
        File.WriteAllText(Path.Combine(root, "Images", "tray-running.png"), content);
        File.WriteAllText(Path.Combine(root, "Images", "tray-paused.png"), content);
        File.WriteAllText(Path.Combine(root, "Images", "only-old.txt"), content);
        File.WriteAllText(Path.Combine(root, "ExtensionData", "sample", "config.json"), "{\"enabled\":true}");
        File.WriteAllText(Path.Combine(root, "logs", "old.log"), "log");
        File.WriteAllText(Path.Combine(root, "TempData", "temp.tmp"), "tmp");
        File.WriteAllText(Path.Combine(databaseDir, "Backups", "old.db"), "backup");

        string actionPageDb = Path.Combine(databaseDir, "ActionPage.db");
        CreateDatabase(actionPageDb, new[]
        {
            "CREATE TABLE SchemaVersion (Id INTEGER PRIMARY KEY, Version INTEGER);",
            "INSERT INTO SchemaVersion (Id, Version) VALUES (1, 3);",
            "CREATE TABLE Scenes (SceneName TEXT, SceneIconPath TEXT, SceneCount INTEGER, SceneTag TEXT PRIMARY KEY, AutoReturnToFirstPage BOOLEAN, SceneProcess TEXT);",
            "CREATE TABLE scene1 (ButtonID INTEGER PRIMARY KEY);"
        });
        Execute(actionPageDb,
            "INSERT INTO Scenes (SceneName, SceneIconPath, SceneCount, SceneTag, AutoReturnToFirstPage, SceneProcess) " +
            "VALUES (@name, @path, 1, 'scene1', 0, 'app.exe');",
            ("@name", "场景1"), ("@path", Path.Combine(root, "Images", "scene.png")));

        string buttonDb = Path.Combine(databaseDir, "Button.db");
        CreateDatabase(buttonDb, new[]
        {
            "CREATE TABLE SchemaVersion (Id INTEGER PRIMARY KEY, Version INTEGER);",
            "INSERT INTO SchemaVersion (Id, Version) VALUES (1, 3);",
            "CREATE TABLE \"scene1\" (ButtonID INTEGER PRIMARY KEY, Title TEXT, Location TEXT, ImagePath TEXT, Data1 TEXT, Data2 TEXT, Data3 TEXT, Description TEXT, CreateTime DATETIME, LatestEditTime DATETIME, ActionType TEXT, UsedTimes INTEGER);"
        });
        Execute(buttonDb,
            "INSERT INTO \"scene1\" (ButtonID, Title, Location, ImagePath) VALUES (1, @title, 'test.exe', @path);",
            ("@title", content), ("@path", Path.Combine(root, "Images", "local.png")));

        string settingDb = Path.Combine(databaseDir, "Setting.db");
        CreateDatabase(settingDb, new[]
        {
            "CREATE TABLE SchemaVersion (Id INTEGER PRIMARY KEY, Version INTEGER);",
            "INSERT INTO SchemaVersion (Id, Version) VALUES (1, 3);",
            "CREATE TABLE Convention (ID INTEGER PRIMARY KEY, TrayIconPathRunning TEXT, TrayIconPathPaused TEXT);",
            "CREATE TABLE OpenMainWindow (ID INTEGER PRIMARY KEY);",
            "CREATE TABLE BlacklistRule (ID INTEGER PRIMARY KEY);",
            "CREATE TABLE BlacklistSetting (ID INTEGER PRIMARY KEY);",
            "CREATE TABLE Appearance (Id INTEGER PRIMARY KEY, BackgroundImagePath TEXT);",
            "CREATE TABLE McpSettings (Id INTEGER PRIMARY KEY);"
        });
        Execute(settingDb,
            "INSERT INTO Convention (ID, TrayIconPathRunning, TrayIconPathPaused) VALUES (1, @running, @paused);",
            ("@running", Path.Combine(root, "Images", "tray-running.png")),
            ("@paused", Path.Combine(root, "Images", "tray-paused.png")));
        Execute(settingDb,
            "INSERT INTO Appearance (Id, BackgroundImagePath) VALUES (1, @path);",
            ("@path", Path.Combine(root, "Images", "background.png")));

        File.WriteAllText(Path.Combine(databaseDir, "old-marker.txt"), content);
        return root;
    }

    private string GetTestRoot(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "shortpad-config-tests", name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _roots.Add(root);
        return root;
    }

    private static void CreateDatabase(string path, IEnumerable<string> statements)
    {
        SQLiteConnection.CreateFile(path);
        using var connection = new SQLiteConnection($"Data Source={path};Pooling=false;");
        connection.Open();
        foreach (string statement in statements)
        {
            using var command = new SQLiteCommand(statement, connection);
            command.ExecuteNonQuery();
        }
    }

    private static void Execute(string path, string sql, params (string Name, object Value)[] parameters)
    {
        using var connection = new SQLiteConnection($"Data Source={path};Pooling=false;");
        connection.Open();
        using var command = new SQLiteCommand(sql, connection);
        foreach (var parameter in parameters)
            command.Parameters.AddWithValue(parameter.Name, parameter.Value);
        command.ExecuteNonQuery();
    }

    private static string ReadScalar(string root, string database, string sql)
    {
        using var connection = new SQLiteConnection($"Data Source={Path.Combine(root, "Database", database)};Pooling=false;");
        connection.Open();
        using var command = new SQLiteCommand(sql, connection);
        return Convert.ToString(command.ExecuteScalar()) ?? string.Empty;
    }

    private static string ReadButtonTitle(string root) => ReadScalar(root, "Button.db",
        "SELECT Title FROM \"scene1\" WHERE ButtonID = 1;");

    private static void UpdateManifest(string archivePath, Action<JsonObject> mutate)
    {
        using var stream = new FileStream(archivePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Update);
        var entry = Assert.Single(zip.Entries, item => item.FullName == "manifest.json");
        JsonObject manifest;
        using (var reader = new StreamReader(entry.Open()))
            manifest = JsonNode.Parse(reader.ReadToEnd())!.AsObject();
        mutate(manifest);
        entry.Delete();
        var replacement = zip.CreateEntry("manifest.json");
        using var writer = new StreamWriter(replacement.Open(), new UTF8Encoding(false));
        writer.Write(manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Dispose()
    {
        SQLiteConnection.ClearAllPools();
        foreach (string root in _roots)
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
            catch { }
        }
    }
}
