using Shortpad.Contracts.Models;
using Shortpad.Actions;
using Shortpad.Database.Core;
using System.Data.SQLite;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 动作写入的原子性测试。数据库位于临时目录，不接触用户数据。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public sealed class ButtonDatabaseTests : IDisposable
{
    private const string Table = "common";
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(), "shortpad-tests", Guid.NewGuid().ToString("N"));

    public ButtonDatabaseTests()
    {
        Directory.CreateDirectory(_folder);

        // 兜底保护：路径未指向临时目录时立即失败，避免污染用户数据
        string root = Shortpad.Helpers.Platform.AppPathHelper.AppDataRoot;
        if (!root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"测试数据根目录不在临时目录内，已中止：{root}。请确认测试输出目录下存在指向临时目录的 settings.ini。");
        }
    }

    public void Dispose()
    {
        SQLiteConnection.ClearAllPools();

        // ButtonDatabase 把库放在 AppPathHelper 的共享目录下，用完要清理。
        // 注意：这里只删本用例自己产生的库，不能删整个目录，
        // 否则会连带清掉 Setting.db 等共享库，让已持有静态缓存的用例（如 AppStateManager）
        // 在下次访问时报 "no such table"。
        TryDelete(Path.Combine(Shortpad.Helpers.Platform.AppPathHelper.DatabaseFolder, "Button.db"));
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>删除单个库文件，文件不存在或仍被占用时忽略</summary>
    private static void TryDelete(string filePath)
    {
        try { if (File.Exists(filePath)) File.Delete(filePath); } catch { }
    }

    [Fact]
    public void Import_CreatesNewIdentityEvenWhenReplacingAnExistingAction()
    {
        var db = CreateDatabase();
        Insert(db, 100, "原动作");
        Insert(db, 101, "导出来源");
        var original = db.GetButtonDataByID(100, Table);
        var source = db.GetButtonDataByID(101, Table);
        string file = Path.Combine(_folder, "action.json");
        File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(source));

        db.ImportJsonDataToList(Table, file, 100);
        var imported = db.GetButtonDataByID(100, Table);
        Assert.Equal(source.Title, imported.Title);
        Assert.True(Guid.TryParseExact(imported.ActionUid, "N", out _));
        Assert.NotEqual(original.ActionUid, imported.ActionUid);
        Assert.NotEqual(source.ActionUid, imported.ActionUid);

        db.ImportJsonDataToList(Table, file, 102);
        Assert.NotEqual(imported.ActionUid, db.GetButtonDataByID(102, Table).ActionUid);
    }

    [Fact]
    public void IncreaseActionUsedTimes_DoesNotCountReplacementAction()
    {
        var db = CreateDatabase();
        Insert(db, 100, "原动作");
        string originalUid = db.GetButtonDataByID(100, Table).ActionUid;
        var replacement = new ButtonData
        {
            ButtonID = 100, Title = "替换动作", ActionType = ActionType.OpenFile,
            ActionUid = Guid.NewGuid().ToString("N"), UsedTimes = 0
        };
        db.UpdateAction(replacement, Table);

        db.IncreaseActionUsedTimes(100, Table, originalUid);
        Assert.Equal(0, db.GetButtonDataByID(100, Table).UsedTimes);
        db.IncreaseActionUsedTimes(100, Table, replacement.ActionUid);
        Assert.Equal(1, db.GetButtonDataByID(100, Table).UsedTimes);
    }

    [Fact]
    public void ActionIdentity_SurvivesEditMoveAndSwap_ButCopyGetsNewIdentity()
    {
        var db = CreateDatabase();
        Insert(db, 100, "原动作");
        string original = db.GetButtonDataByID(100, Table).ActionUid;
        Assert.True(Guid.TryParseExact(original, "N", out _));
        db.UpdateAction(new ButtonData { ButtonID = 100, Title = "编辑", ActionType = ActionType.OpenFile }, Table);
        Assert.Equal(original, db.GetButtonDataByID(100, Table).ActionUid);
        Assert.True(db.ExchangeButtonID(100, Table, 101, Table, copy: true));
        string copy = db.GetButtonDataByID(101, Table).ActionUid;
        Assert.NotEqual(original, copy);
        Assert.True(db.ExchangeButtonID(100, Table, 102, Table, copy: false));
        Assert.Equal(original, db.GetButtonDataByID(102, Table).ActionUid);
        Assert.True(db.ExchangeButtonID(102, Table, 101, Table, copy: false));
        Assert.Equal(original, db.GetButtonDataByID(101, Table).ActionUid);
        Assert.Equal(copy, db.GetButtonDataByID(102, Table).ActionUid);
    }

    [Fact]
    public void SearchSelectionResolvesMovedActionAndRejectsChangedContent()
    {
        var db = CreateDatabase();
        Insert(db, 100, "原动作");
        var selected = db.GetButtonDataByID(100, Table);
        Assert.True(db.ExchangeButtonID(100, Table, 101, Table, copy: false));
        var index = new ActionIdentityIndex(db.GetAllButtons());
        var resolved = ActionSelectionResolver.Resolve(selected, Table, index, db.GetButtonDataByID);
        Assert.NotNull(resolved);
        Assert.Equal(101, resolved.Value.Data.ButtonID);

        var edited = db.GetButtonDataByID(101, Table);
        edited.Title = "修改后的动作";
        db.UpdateAction(edited, Table);
        Assert.Null(ActionSelectionResolver.Resolve(selected, Table, index, db.GetButtonDataByID));
    }

    [Fact]
    public void ExchangeButtonID_SwapsBothSlots_WhenTargetOccupied()
    {
        var db = CreateDatabase();
        Insert(db, 100, "源动作");
        Insert(db, 101, "目标动作");

        Assert.True(db.ExchangeButtonID(100, Table, 101, Table, copy: false));

        Assert.Equal("目标动作", Read("common", 100)?.Title);
        Assert.Equal("源动作", Read("common", 101)?.Title);
    }

    [Fact]
    public void ExchangeButtonID_CopiesAndKeepsSource_WithCtrlDrag()
    {
        var db = CreateDatabase();
        Insert(db, 100, "源动作");

        Assert.True(db.ExchangeButtonID(100, Table, 105, Table, copy: true));

        Assert.Equal("源动作", Read("common", 100)?.Title); // 源动作保留
        Assert.Equal("源动作", Read("common", 105)?.Title);
    }

    [Fact]
    public void ExchangeButtonID_RefusesToOverwrite_WhenCopying()
    {
        var db = CreateDatabase();
        Insert(db, 100, "源动作");
        Insert(db, 101, "目标动作");

        Assert.False(db.ExchangeButtonID(100, Table, 101, Table, copy: true));

        // 拒绝覆盖时两格都必须保持原样
        Assert.Equal("源动作", Read("common", 100)?.Title);
        Assert.Equal("目标动作", Read("common", 101)?.Title);
    }

    [Fact]
    public void ExchangeButtonID_MovesIntoSeparateTable()
    {
        var db = CreateDatabase();
        Insert(db, 100, "源动作");
        Insert(db, 101, "目标动作");

        Assert.True(db.ExchangeButtonID(100, Table, 101, Table, copy: false));
        Assert.Equal("目标动作", Read("common", 100)?.Title);

        Assert.True(db.ExchangeButtonID(100, Table, 110, Table, copy: false));
        Assert.Null(Read("common", 100));
        Assert.Equal("目标动作", Read("common", 110)?.Title);
    }

    [Fact]
    public void ExchangeButtonID_FillsEmptySlot()
    {
        var db = CreateDatabase();
        Insert(db, 100, "源动作");

        Assert.True(db.ExchangeButtonID(100, Table, 105, Table, copy: false));

        Assert.Null(Read("common", 100));
        Assert.Equal("源动作", Read("common", 105)?.Title);
    }

    [Fact]
    public void ExchangeButtonID_ReturnsFalse_WhenSourceIsEmpty()
    {
        var db = CreateDatabase();
        Insert(db, 101, "目标动作");

        // 以前这里会因空引用抛异常，现在应安静返回 false 且不改动数据
        Assert.False(db.ExchangeButtonID(100, Table, 101, Table, copy: false));
        Assert.Equal("目标动作", Read("common", 101)?.Title);
    }

    [Fact]
    public void ExchangeButtonID_KeepsIdsStable_AfterSwap()
    {
        var db = CreateDatabase();
        Insert(db, 100, "A");
        Insert(db, 101, "B");
        Insert(db, 102, "C");

        Assert.True(db.ExchangeButtonID(100, Table, 101, Table, copy: false));

        Assert.Equal(new[] { 100, 101, 102 }, ReadAllIds());
    }

    [Fact]
    public void DeleteAction_RemovesOnlyRequestedAction()
    {
        var db = CreateDatabase();
        Insert(db, 100, "保留");
        Insert(db, 101, "删除");

        db.DeleteAction(101, Table);

        Assert.Equal("保留", Read("common", 100)?.Title);
        Assert.Null(Read("common", 101));
    }

    [Fact]
    public void GetButtonsByTitle_IgnoresNonButtonTables()
    {
        // 同库里还放着 SchemaVersion 这类结构管理表（数据库升级时写入），
        // 它没有 Title 列。若把它当成动作表去查，SearchWindow 搜索会直接抛
        // 应包含 SQLite 错误："no such column: Title"。
        var db = CreateDatabase();
        Insert(db, 100, "记事本");

        using (var connection = db.OpenConnection())
        using (var command = new SQLiteCommand(
            "CREATE TABLE SchemaVersion (Id INTEGER PRIMARY KEY CHECK (Id = 1), Version INTEGER NOT NULL);", connection))
        {
            command.ExecuteNonQuery();
        }

        var results = db.GetButtonsByTitle("记事本");

        Assert.Single(results);
        Assert.Equal(100, results[0].Data.ButtonID);
        Assert.Equal(Table, results[0].TableName);
    }

    [Fact]
    public void GetAllTableNames_ExcludesNonButtonTables()
    {
        var db = CreateDatabase();

        using (var connection = db.OpenConnection())
        using (var command = new SQLiteCommand(
            "CREATE TABLE SchemaVersion (Id INTEGER PRIMARY KEY CHECK (Id = 1), Version INTEGER NOT NULL);", connection))
        {
            command.ExecuteNonQuery();
        }

        var names = db.GetAllTableNames();

        Assert.DoesNotContain("SchemaVersion", names);
        Assert.Contains("common", names);
        Assert.Contains("_global", names);
    }

    [Fact]
    public void GetAllButtons_IgnoresNonButtonTables()
    {
        // GetAllButtons 供 MCP 搜索使用，走的是同一套表遍历，同样会被结构表绊倒
        var db = CreateDatabase();
        Insert(db, 100, "记事本");

        using (var connection = db.OpenConnection())
        using (var command = new SQLiteCommand(
            "CREATE TABLE SchemaVersion (Id INTEGER PRIMARY KEY CHECK (Id = 1), Version INTEGER NOT NULL);", connection))
        {
            command.ExecuteNonQuery();
        }

        var all = db.GetAllButtons();

        Assert.Contains(all, item => item.TableName == Table && item.Data.ButtonID == 100);
    }

    private ButtonDatabase CreateDatabase()
    {
        string path = Path.Combine(_folder, "Button.db");
        SQLiteConnection.CreateFile(path);

        var db = new ButtonDatabase();
        return db;
    }

    private static ButtonData Insert(ButtonDatabase db, int buttonId, string title)
    {
        var data = new ButtonData
        {
            ButtonID = buttonId,
            Title = title,
            ActionType = ActionType.OpenFile,
            CreateTime = DateTime.Now,
            LatestEditTime = DateTime.Now,
            UsedTimes = 0
        };
        db.UpdateAction(data, Table);

        // 先确认写入真的落到库里，避免后续断言因空库而"假通过"
        var written = db.GetButtonDataByID(buttonId, Table);
        Assert.True(written != null, $"写入未生效：{Table}.{buttonId} 读回为空");
        Assert.Equal(title, written!.Title); // 确认两条数据没有被写进同一行
        return data;
    }

    private ButtonData? Read(string tableName, int buttonId) => new ButtonDatabase().GetButtonDataByID(buttonId, tableName);

    private IEnumerable<int> ReadAllIds()
        => new ButtonDatabase().GetButtonDataByTableName(Table).Select(b => b.ButtonID).OrderBy(id => id);
}
