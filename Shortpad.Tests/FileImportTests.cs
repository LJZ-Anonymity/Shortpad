using Shortpad.Platform.Windows;
using System.IO;
using Shortpad.Platform.Files;
using Shortpad.Services.Files;
using Shortpad.Database.Core;
using Shortpad.Search;
using Shortpad.Services.Search;
using Shortpad.Helpers.Platform;
using Xunit;

namespace Shortpad.Tests;

public sealed class FileImportTests
{
    [Fact]
    public void DisposedPipeCannotStartAndCanBeDisposedAgain()
    {
        var pipe = new FileImportPipe(_ => false);
        pipe.Dispose();
        pipe.Dispose();
        Assert.Throws<ObjectDisposedException>(() => pipe.Start());
    }

    [Theory]
    [InlineData("--add-file")]
    [InlineData("--add-file|relative.txt")]
    [InlineData("--add-file|C:\\test.txt|--run")]
    [InlineData("--add-file|--exec")]
    public void RejectsMalformedArguments(string arguments)
        => Assert.False(FileImportPath.TryParseArguments(arguments.Split('|'), out _));

    [Fact]
    public async Task PipeForwardsOnlyExistingPathAndRejectsBusyRequest()
    {
        string dir = Path.Combine(Path.GetTempPath(), "shortpad-pipe-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "中文 空格.txt");
        File.WriteAllText(file, "test");
        string name = "Shortpad.FileImport.Test." + Guid.NewGuid().ToString("N");
        string? received = null;
        try
        {
            var diagnostics = new System.Collections.Concurrent.ConcurrentQueue<string>();
            using var pipe = new FileImportPipe(path => { if (received != null) return false; received = path; return true; }, name, diagnostics.Enqueue);
            pipe.Start();
            Assert.True(FileImportPath.TryParseArguments(["--add-file", file], out var parsed));
            Assert.Equal(file, parsed);
            bool forwarded = await FileImportPipe.ForwardAsync(file, testPipeName: name, diagnostic: diagnostics.Enqueue);
            Assert.True(forwarded, string.Join(",", diagnostics));
            Assert.Equal(file, received);
            Assert.False(await FileImportPipe.ForwardAsync(file, testPipeName: name));
            Assert.False(await FileImportPipe.ForwardAsync(Path.Combine(dir, "missing.txt"), testPipeName: name));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ImportDoesNotOverwriteAndInvalidatesSearch()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        var db = new ButtonDatabase();
        string table = "fileimport_" + Guid.NewGuid().ToString("N");
        db.CreateButtonTable(table);
        try
        {
            string path = Path.Combine(Path.GetTempPath(), "中文 文件.txt");
            var first = FileActionFactory.Create(path, 11, "");
            Assert.Equal("saved", db.TryInsertFileAction(first, table));
            var occupied = FileActionFactory.Create(Path.Combine(Path.GetTempPath(), "other.txt"), 11, "");
            Assert.Equal("occupied", db.TryInsertFileAction(occupied, table));
            var duplicate = FileActionFactory.Create(path, 12, "");
            Assert.Equal("duplicate", db.TryInsertFileAction(duplicate, table));
            Assert.Equal(path, db.GetButtonDataByID(11, table).Location);
            var search = new WindowsSearchService();
            Assert.Contains(search.Query("中文 文件", default), x => x.Value.Table == table);
        }
        finally { db.DeleteButtonTable(table); }
    }

    [Fact]
    public void ExplorerCommandQuotesExecutableAndPathPlaceholder()
    {
        Assert.Equal(@"""C:\Program Files\Shortpad\Shortpad.exe"" --add-file ""%1""",
            ExplorerFileVerb.Command(@"C:\Program Files\Shortpad\Shortpad.exe"));
        Assert.Throws<ArgumentException>(() => ExplorerFileVerb.Command("bad.exe"));
    }

    private sealed class FakeVerbStore : IExplorerVerbStore
    {
        public string? ReadCommand() => Command;
        public string? Owner;
        public string? Command;
        public int Writes;
        public string? ReadOwner() => Owner;
        public void Write(string command, string executable, string owner) { Owner = owner; Command = command; Writes++; }
        public void Delete() { Owner = null; Command = null; Writes++; }
    }

    [Fact]
    public void RegistrationIsOptInOwnedAndCanFollowMovedExecutable()
    {
        var store = new FakeVerbStore();
        Assert.Null(store.Owner);
        Assert.False(ExplorerFileVerb.Inspect(@"C:\Apps\Shortpad.exe", store).Enabled);
        Assert.Equal(0, store.Writes);
        ExplorerFileVerb.SetEnabled(true, @"C:\Apps\Shortpad.exe", store);
        Assert.True(ExplorerFileVerb.Inspect(@"C:\Apps\Shortpad.exe", store).Enabled);
        Assert.Null(ExplorerFileVerb.Inspect(@"D:\Custom Path\Shortpad.exe", store).Enabled);
        Assert.Contains(@"C:\Apps\Shortpad.exe", store.Command);
        ExplorerFileVerb.SetEnabled(true, @"D:\Custom Path\Shortpad.exe", store);
        Assert.Contains(@"D:\Custom Path\Shortpad.exe", store.Command);
        ExplorerFileVerb.SetEnabled(false, "", store);
        Assert.Null(store.Owner);
        store.Owner = "another application";
        int writes = store.Writes;
        ExplorerFileVerb.SetEnabled(true, @"C:\Apps\Shortpad.exe", store);
        ExplorerFileVerb.SetEnabled(false, "", store);
        Assert.Equal(writes, store.Writes);
    }

    [Fact]
    public void SelectorCancelDoesNotWriteAndConfirmedSaveUsesChosenSlot()
    {
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        string table = "importscene_" + Guid.NewGuid().ToString("N");
        string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + " 中文.txt");
        File.WriteAllText(file, "test");
        var pages = new ActionPageDatabase();
        var db = new ButtonDatabase();
        db.CreateButtonTable(table);
        pages.CreateActionPageTable(table);
        pages.UpdateSceneTable(new Shortpad.Models.SceneData
        {
            SceneName = table, SceneTag = table, SceneIconPath = "", SceneProcess = "", SceneCount = 1
        });
        pages.UpdateActionPageTable(table, table + "0", "测试");
        try
        {
            WpfTestHost.Run(() =>
            {
                var window = new FileImportWindow(file) { ShowActivated = false, Opacity = 0 };
                window.Show();
                try
                {
                    var field = typeof(FileImportWindow).GetField("pages", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                    var list = (System.Windows.Controls.ListBox)field.GetValue(window)!;
                    list.SelectedItem = list.Items.Cast<object>().Single(x =>
                        (string)x.GetType().GetProperty("Table")!.GetValue(x)! == table);
                    var slotsField = typeof(FileImportWindow).GetField("slots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
                    var slots = (System.Windows.Controls.Primitives.UniformGrid)slotsField.GetValue(window)!;
                    var empty = slots.Children.OfType<System.Windows.Controls.Button>().First(b => b.IsEnabled);
                    empty.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                }
                finally { window.Close(); }
            });
            Assert.Empty(db.GetButtonDataByTableName(table));
            Assert.Equal("已添加文件动作。", FileActionFactory.Save(file, table, 11));
            Assert.Equal(file, db.GetButtonDataByID(11, table).Location);
            Assert.Contains("同名", FileActionFactory.Save(file, table, 12));
            Assert.Single(db.GetButtonDataByTableName(table));
        }
        finally
        {
            db.DeleteButtonTable(table);
            pages.DeleteActionPageTable(table);
            pages.DeleteScene(table);
            File.Delete(file);
        }
    }
}
