using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Shortpad.Contracts.Models;
using Shortpad.Windows.MainWindows;
using Shortpad.Services.Search;
using Shortpad.Database.Core;
using Shortpad.Helpers.Platform;
using System.IO;
using System.Diagnostics;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class SearchWindowInteractionTests
{
    [Fact]
    public void IsolatedWindow_DebouncesCancelsAndPreservesActions()
    {
        WpfTestHost.Run(() =>
        {
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Run()
            {
                try { await ExerciseAsync(); }
                catch (Exception ex) { failure = ex; }
                finally { frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Run);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Search window interaction failed", failure);
        });
    }

    private static async Task ExerciseAsync()
    {
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        var queries = new System.Collections.Concurrent.ConcurrentQueue<string>();
        string? executed = null, context = null, bing = null;
        List<(ButtonData Data, string TableName)> Lookup(string query, CancellationToken token)
        {
            queries.Enqueue(query);
            if (query == "slow")
            {
                entered.TrySetResult(true);
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            }
            return [(new ButtonData { ButtonID = 1, Title = query }, "_global")];
        }
        SearchWindow Create() => new(Lookup,
            (data, table) => { executed = table + ":" + data.Title; return Task.CompletedTask; },
            (button, table) => context = table + ":" + ((ButtonData)((Tuple<string, ButtonData>)button.Tag).Item2).Title,
            query => bing = query, false)
        { ShowActivated = false, Opacity = 0, WindowStartupLocation = WindowStartupLocation.Manual };

        static async Task Until(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!condition())
            {
                if (DateTime.UtcNow >= deadline) throw new TimeoutException("UI condition not met");
                await Task.Delay(20);
            }
        }

        var window = Create();
        window.Show();
        try
        {
            var box = (TextBox)window.FindName("SearchBox");
            var panel = (StackPanel)window.FindName("stackPanel");
            var debounce = Stopwatch.StartNew();
            box.Text = "discard";
            box.Text = "slow";
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.DoesNotContain("discard", queries);
            Assert.True(debounce.ElapsedMilliseconds >= 80, "搜索应经过防抖等待");
            box.Text = "new";
            Assert.Empty(panel.Children.OfType<Button>().Where(b => b.Tag is Tuple<string, ButtonData>));
            release.Set();
            await Until(() => panel.Children.OfType<Button>().Any(b => b.Tag is Tuple<string, ButtonData>));
            var result = Assert.Single(panel.Children.OfType<Button>().Where(b => b.Tag is Tuple<string, ButtonData>));
            Assert.Equal("new", ((Tuple<string, ButtonData>)result.Tag).Item2.Title);
            result.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
                { RoutedEvent = UIElement.MouseRightButtonDownEvent });
            Assert.Equal("_global:new", context);
            result.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => executed != null);
            Assert.Equal("_global:new", executed);
            var source = PresentationSource.FromVisual(window)!;
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Enter)
                { RoutedEvent = Keyboard.KeyDownEvent });
            Assert.Equal("new", bing);
            bing = null;
            var composition = new TextComposition(InputManager.Current, box, "拼", TextCompositionAutoComplete.Off);
            TextCompositionManager.StartComposition(composition);
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Enter)
                { RoutedEvent = Keyboard.KeyDownEvent });
            Assert.Null(bing);
            TextCompositionManager.CompleteComposition(composition);
            string committedText = box.Text;
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Enter)
                { RoutedEvent = Keyboard.KeyDownEvent });
            Assert.Equal(committedText, bing);
            box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, Key.Escape)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        }
        finally
        {
            release.Set();
            if (window.IsVisible) window.Close();
        }

        var reopened = Create();
        reopened.Show();
        try
        {
            var box = (TextBox)reopened.FindName("SearchBox");
            box.Text = "reopened";
            var panel = (StackPanel)reopened.FindName("stackPanel");
            await Until(() => panel.Children.OfType<Button>().Any(b => b.Tag is Tuple<string, ButtonData>));
            Assert.Equal("reopened", ((Tuple<string, ButtonData>)panel.Children.OfType<Button>()
                .Single(b => b.Tag is Tuple<string, ButtonData>).Tag).Item2.Title);
        }
        finally { reopened.Close(); }

        var firstData = new ButtonData { ButtonID = 11, Title = "A" };
        var secondData = new ButtonData { ButtonID = 12, Title = "B" };
        var orderedWindow = new SearchWindow((query, _) => query == "first"
                ? [(firstData, "common"), (secondData, "common")] : [(secondData, "common"), (firstData, "common")],
            null, null, null, false) { ShowActivated = false, Opacity = 0 };
        orderedWindow.Show();
        try
        {
            var box = (TextBox)orderedWindow.FindName("SearchBox");
            var panel = (StackPanel)orderedWindow.FindName("stackPanel");
            Button[] Results() => panel.Children.OfType<Button>().Where(x => x.Tag is Tuple<string, ButtonData>).ToArray();
            string Title(Button button) => ((Tuple<string, ButtonData>)button.Tag).Item2.Title;
            box.Text = "first";
            await Until(() => Results().Length == 2 && Results()[0].IsEnabled);
            Assert.Equal(new[] { "A", "B" }, Results().Select(Title));
            box.Text = "reverse";
            await Until(() => Results().Length == 2 && Title(Results()[0]) == "B" && Results()[0].IsEnabled);
            Assert.Equal(new[] { "B", "A" }, Results().Select(Title));
            orderedWindow.targetButton = Results()[0];
            orderedWindow.DeleteButton();
            Assert.Equal("A", Title(Assert.Single(Results())));
            box.Text = "again";
            await Until(() => Results().Length == 2 && Results()[0].IsEnabled);
            Assert.Equal(new[] { "B", "A" }, Results().Select(Title));
        }
        finally { orderedWindow.Close(); }

        string? launched = null;
        var service = new WindowsSearchService((_, _) => [], () => [new("Editor", "fake-app", false)]);
        var appWindow = new SearchWindow((_, _) => [], null, null, null, false, service,
            app => { launched = app.Location; return Task.CompletedTask; })
            { ShowActivated = false, Opacity = 0 };
        appWindow.Show();
        try
        {
            ((TextBox)appWindow.FindName("SearchBox")).Text = "#Editor";
            var panel = (StackPanel)appWindow.FindName("stackPanel");
            await Until(() => panel.Children.OfType<Button>().Any(b => b.Tag is ApplicationSearchTarget));
            var app = panel.Children.OfType<Button>().Single(b => b.Tag is ApplicationSearchTarget);
            Assert.Null(launched);
            app.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => launched != null);
            Assert.Equal("fake-app", launched);
        }
        finally { appWindow.Close(); }

        // 使用真实 SQLite 提供者和窗口，数据仅写入测试临时根目录。
        Assert.StartsWith(Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        var database = new ButtonDatabase();
        string table = "searchtest_" + Guid.NewGuid().ToString("N");
        database.CreateButtonTable(table);
        SearchWindow? databaseWindow = null;
        try
        {
            string title = "临时搜索" + Guid.NewGuid().ToString("N");
            using (var connection = database.OpenConnection())
            using (var command = new System.Data.SQLite.SQLiteCommand(
                $"INSERT INTO {ButtonDatabase.QuoteIdentifier(table)} (ButtonID, Title, ActionType, CreateTime, LatestEditTime, UsedTimes) VALUES (1, @title, 'OpenFile', @now, @now, 0)", connection))
            {
                command.Parameters.AddWithValue("@title", title);
                command.Parameters.AddWithValue("@now", DateTime.Now);
                command.ExecuteNonQuery();
            }
            string? invoked = null;
            var databaseService = new WindowsSearchService(applications: () => []);
            databaseWindow = new SearchWindow((_, _) => [], (data, name) =>
            {
                invoked = name + ":" + data.Title;
                return Task.CompletedTask;
            }, null, null, false, databaseService) { ShowActivated = false, Opacity = 0 };
            databaseWindow.Show();
            ((TextBox)databaseWindow.FindName("SearchBox")).Text = title;
            var panel = (StackPanel)databaseWindow.FindName("stackPanel");
            await Until(() => panel.Children.OfType<Button>().Any(b => b.Tag is Tuple<string, ButtonData>));
            var result = Assert.Single(panel.Children.OfType<Button>().Where(b => b.Tag is Tuple<string, ButtonData>));
            Assert.Null(invoked);
            result.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => invoked != null);
            Assert.Equal(table + ":" + title, invoked);
            databaseWindow.Close();

            int? contextId = null;
            databaseWindow = new SearchWindow((_, _) => [], null, (button, name) =>
            {
                Assert.Equal(table, name);
                contextId = ((Tuple<string, ButtonData>)button.Tag).Item2.ButtonID;
            }, null, false, databaseService) { ShowActivated = false, Opacity = 0 };
            databaseWindow.Show();
            ((TextBox)databaseWindow.FindName("SearchBox")).Text = title;
            panel = (StackPanel)databaseWindow.FindName("stackPanel");
            await Until(() => panel.Children.OfType<Button>().Any(b => b.Tag is Tuple<string, ButtonData>));
            result = Assert.Single(panel.Children.OfType<Button>().Where(b => b.Tag is Tuple<string, ButtonData>));
            using (var connection = database.OpenConnection())
            using (var command = new System.Data.SQLite.SQLiteCommand(
                $"UPDATE {ButtonDatabase.QuoteIdentifier(table)} SET ButtonID = 2 WHERE ButtonID = 1", connection))
                Assert.Equal(1, command.ExecuteNonQuery());
            WindowsSearchService.InvalidateActions();
            result.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
                { RoutedEvent = UIElement.MouseRightButtonDownEvent });
            await Until(() => contextId != null);
            Assert.Equal(2, contextId);
        }
        finally
        {
            databaseWindow?.Close();
            database.DeleteButtonTable(table);
        }
    }
}
