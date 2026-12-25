using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Shortpad.Contracts.Models;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class SearchResultCapacityTests
{
    [Fact]
    public void HoverExpandsOnlyForMoreThanFiveResults()
    {
        WpfTestHost.Run(() =>
        {
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Run()
            {
                var window = new SearchWindow((query, _) =>
                {
                    int count = int.Parse(query);
                    return Enumerable.Range(1, count).Select(i =>
                        (new ButtonData { ButtonID = i, Title = "结果 " + i }, "_test")).ToList();
                }, (_, _) => Task.CompletedTask, (_, _) => { }, _ => { }, false)
                { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
                try
                {
                    window.Show();
                    var box = (TextBox)window.FindName("SearchBox");
                    var area = (Grid)window.FindName("ResultsArea");
                    var bar = (ScrollBar)window.FindName("ScrollBar");
                    var viewer = (ScrollViewer)window.FindName("ScrollViewer");
                    var panel = (StackPanel)window.FindName("stackPanel");
                    foreach (int count in new[] { 0, 1, 4, 5, 6, 15, 5, 0 })
                    {
                        box.Text = count.ToString();
                        await Task.Delay(250);
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Assert.Equal(count, panel.Children.OfType<Button>().Count(b => b.Tag is Tuple<string, ButtonData>));
                        double height = window.ActualHeight;
                        double viewport = viewer.ActualHeight;
                        Assert.Equal(265, viewer.MaxHeight);
                        area.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseEnterEvent });
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Assert.Equal(count > 5 ? Visibility.Visible : Visibility.Collapsed, bar.Visibility);
                        Assert.Equal(count > 5 ? 424 : 265, viewer.MaxHeight);
                        if (count > 5)
                        {
                            Assert.True(viewer.ActualHeight > viewport);
                            Assert.True(window.ActualHeight > height);
                            if (count == 15)
                            {
                                viewer.ScrollToEnd();
                                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                                Assert.True(viewer.VerticalOffset > 0);
                            }
                        }
                        else Assert.Equal(height, window.ActualHeight, 1);
                        area.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.MouseLeaveEvent });
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        Assert.Equal(Visibility.Collapsed, bar.Visibility);
                        Assert.Equal(265, viewer.MaxHeight);
                    }
                    box.Text = "/";
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.Equal(Visibility.Collapsed, bar.Visibility);
                    box.Clear();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.Equal(Visibility.Collapsed, bar.Visibility);
                }
                catch (Exception ex) { failure = ex; }
                finally { window.Close(); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Run);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Search capacity regression", failure);
        });
    }
}
