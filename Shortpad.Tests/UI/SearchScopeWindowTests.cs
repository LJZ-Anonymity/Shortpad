using Shortpad.Platform.Interaction;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Shortpad.Search;
using Shortpad.Services.Search;
using Shortpad.Windows.MainWindows;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class SearchScopeWindowTests(ITestOutputHelper output)
{
    [Fact]
    public void WindowSearch_RejectsInvalidAndCancelledTargets()
    {
        var search = new Shortpad.Platform.Windows.WindowsOpenWindowSearch();
        Assert.Null(search.Read(0));
        Assert.Empty(search.Snapshot(new CancellationToken(true)));
        Assert.False(search.Activate(new OpenWindowTarget(0, 0, "test", "test")));
    }

    [Fact]
    public void WindowIcon_UsesTargetWindowAndRejectsMismatchedProcess()
    {
        WpfTestHost.Run(() =>
        {
            var pixels = new byte[16 * 16 * 4];
            for (int i = 0; i < pixels.Length; i += 4) { pixels[i + 2] = 255; pixels[i + 3] = 255; }
            var icon = System.Windows.Media.Imaging.BitmapSource.Create(16, 16, 96, 96,
                System.Windows.Media.PixelFormats.Bgra32, null, pixels, 64);
            var window = new Window { Icon = icon, ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
            window.Show();
            try
            {
                var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                var target = new OpenWindowTarget(handle, (uint)Environment.ProcessId, "test", "test");
                var loaded = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(OpenWindowIconLoader.Load(target));
                Assert.True(loaded.IsFrozen);
                Assert.Null(OpenWindowIconLoader.Load(target with { ProcessId = uint.MaxValue }));
                Assert.Null(OpenWindowIconLoader.Load(target with { Handle = 0 }));
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void CommandIcons_FollowThemeChangesOnOpenWindow()
    {
        WpfTestHost.Run(() =>
        {
            var window = new SearchWindow((_, _) => [], null, null, null, false)
                { ShowActivated = false, Opacity = 0, ShowInTaskbar = false };
            window.Show();
            try
            {
                var themedIcons = new Dictionary<string, string>
                {
                    ["RunCommandIcon"] = "ImageBrush",
                    ["OpenUrlIcon"] = "ImageBrush",
                    ["BingSearchIcon"] = "AccentBrush",
                    ["GoogleSearchIcon"] = "ImageBrush"
                };
                System.Windows.Media.Color? light = null;
                foreach (bool dark in new[] { false, true })
                {
                    Shortpad.Helpers.UI.AppThemeHelper.ApplyTheme(dark);
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var expected = ((System.Windows.Media.SolidColorBrush)window.FindResource("ImageBrush")).Color;
                    foreach (var (name, resource) in themedIcons)
                    {
                        var icon = Assert.IsType<Shortpad.UI.UserControls.IconImage>(window.FindName(name));
                        var color = ((System.Windows.Media.SolidColorBrush)window.FindResource(resource)).Color;
                        Assert.Equal(color, ((System.Windows.Media.SolidColorBrush)icon.Color).Color);
                    }
                    var bilibili = Assert.IsType<Shortpad.UI.UserControls.IconImage>(window.FindName("BilibiliSearchIcon"));
                    Assert.Equal(System.Windows.Media.Color.FromRgb(0xD9, 0x57, 0x89),
                        ((System.Windows.Media.SolidColorBrush)bilibili.Color).Color);
                    if (!dark) light = expected;
                    else Assert.NotEqual(light, expected);
                }
            }
            finally { window.Close(); Shortpad.Helpers.UI.AppThemeHelper.ApplyTheme(false); }
        });
    }

    [Fact]
    public void HelpAndPicker_UseWindowKeyboardWithoutExecuting()
    {
        WpfTestHost.Run(() =>
        {
            var window = new SearchWindow((_, _) => [], null, null, _ => throw new Exception("Unexpected search"), false)
                { ShowActivated = false, Opacity = 0 };
            window.Show();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            try
            {
                var source = PresentationSource.FromVisual(window)!;
                var help = (Border)window.FindName("SearchHelp");
                var picker = (ListBox)window.FindName("ScopePicker");
                var box = (TextBox)window.FindName("SearchBox");
                void KeyEvent(Key key, RoutedEvent routed) => window.RaiseEvent(
                    new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = routed });
                KeyEvent(Key.F1, Keyboard.PreviewKeyDownEvent);
                Assert.Equal(Visibility.Visible, help.Visibility);
                KeyEvent(Key.F1, Keyboard.PreviewKeyDownEvent);
                Assert.Equal(Visibility.Visible, help.Visibility);
                KeyEvent(Key.F1, Keyboard.PreviewKeyUpEvent);
                Assert.Equal(Visibility.Collapsed, help.Visibility);
                KeyEvent(Key.F1, Keyboard.PreviewKeyDownEvent);
                typeof(SearchWindow).GetMethod("SearchWindow_Deactivated", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic)?.Invoke(window, [window, EventArgs.Empty]);
                Assert.Equal(Visibility.Collapsed, help.Visibility);
                // 未固定的搜索窗口失焦会关闭；下一次打开需单独测试。
                if (window.IsVisible) window.Close();
                window = new SearchWindow((_, _) => [], null, null, _ => throw new Exception("Unexpected search"), false)
                    { ShowActivated = false, Opacity = 0 };
                window.Show();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                source = PresentationSource.FromVisual(window)!;
                help = (Border)window.FindName("SearchHelp");
                picker = (ListBox)window.FindName("ScopePicker");
                box = (TextBox)window.FindName("SearchBox");
                KeyEvent(Key.F1, Keyboard.PreviewKeyDownEvent);
                KeyEvent(Key.F1, Keyboard.PreviewKeyUpEvent);
                Assert.Equal(Visibility.Collapsed, help.Visibility);
                box.Text = "／";
                Assert.Equal(Visibility.Visible, picker.Visibility);
                KeyEvent(Key.Down, Keyboard.PreviewKeyDownEvent);
                KeyEvent(Key.Enter, Keyboard.PreviewKeyDownEvent);
                Assert.Equal("/win ", box.Text);
                Assert.Equal(Visibility.Collapsed, picker.Visibility);
                box.Text = "/";
                KeyEvent(Key.Escape, Keyboard.PreviewKeyDownEvent);
                Assert.Equal("", box.Text);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void MeasureIsolatedWindow_ColdAndWarm()
    {
        WpfTestHost.Run(() =>
        {
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Run()
            {
                SearchWindow? window = null;
                try
                {
                    Assert.StartsWith(System.IO.Path.GetTempPath(), Shortpad.Helpers.Platform.AppPathHelper.AppDataRoot,
                        StringComparison.OrdinalIgnoreCase);
                    var db = new Shortpad.Database.Core.ButtonDatabase();
                    string table = "scopeperf_" + Guid.NewGuid().ToString("N");
                    db.CreateButtonTable(table);
                    try
                    {
                        using (var connection = db.OpenConnection())
                        using (var cmd = new System.Data.SQLite.SQLiteCommand(
                            $"INSERT INTO {Shortpad.Database.Core.ButtonDatabase.QuoteIdentifier(table)} (ButtonID, Title, ActionType, CreateTime, LatestEditTime, UsedTimes) VALUES (1, 'ScopePerfProbe', 'OpenFile', @now, @now, 0)", connection))
                        {
                            cmd.Parameters.AddWithValue("@now", DateTime.Now);
                            cmd.ExecuteNonQuery();
                        }
                        window = new SearchWindow((_, _) => [], (_, _) => Task.CompletedTask, null, null, false,
                            new WindowsSearchService(applications: () => [])) { ShowActivated = false, Opacity = 0 };
                        window.Show();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                        var box = (TextBox)window.FindName("SearchBox");
                        var panel = (StackPanel)window.FindName("stackPanel");
                        var cold = new List<double>();
                        var warm = new List<double>();
                        foreach (bool isCold in new[] { true, false })
                        {
                            for (int i = 0; i < 30; i++)
                            {
                                box.Text = "";
                                if (isCold) WindowsSearchService.InvalidateActions();
                                else await WindowsSearchService.WarmActionsAsync();
                                var watch = Stopwatch.StartNew();
                                box.Text = "ScopePerfProbe";
                                while (!panel.Children.OfType<Button>().Any(b => b.IsEnabled &&
                                    b.Tag is Tuple<string, Shortpad.Contracts.Models.ButtonData> t && t.Item2.Title == "ScopePerfProbe"))
                                {
                                    if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException();
                                    await Task.Delay(1);
                                }
                                (isCold ? cold : warm).Add(watch.Elapsed.TotalMilliseconds);
                            }
                        }
                        static double P95(List<double> samples) => samples.Order().ElementAt((int)Math.Ceiling(samples.Count * .95) - 1);
                        output.WriteLine($"Isolated WPF input-to-result: cold n={cold.Count}, p95={P95(cold):F1}ms; warm n={warm.Count}, p95={P95(warm):F1}ms");
                    }
                    finally { window?.Close(); window = null; db.DeleteButtonTable(table); }
                }
                catch (Exception ex) { failure = ex; }
                finally { window?.Close(); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Run);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Search timing failed", failure);
        });
    }
}
