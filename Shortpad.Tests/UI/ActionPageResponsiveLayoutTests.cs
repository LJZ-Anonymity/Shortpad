using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shortpad.Helpers.Platform;
using Shortpad.Views.Settings;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class ActionPageResponsiveLayoutTests
{
    [Fact]
    public void Window_AdaptsBetweenColumnsAndRadialPriority()
    {
        Assert.StartsWith(System.IO.Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        WpfTestHost.Run(() =>
        {
            var window = new ActionPageManageWindow("_global")
            {
                Width = 1200, Height = 800, MaxWidth = 2000, MaxHeight = 1200,
                Opacity = 0, ShowActivated = false, ShowInTaskbar = false
            };
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Check()
            {
                try
                {
                    window.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var wheel = (Grid)window.FindName("RadialEditorPanel");
                    var actions = (Grid)window.FindName("ActionAreaPanel");
                    var host = (ContentControl)window.FindName("InlineRadialHost");
                    var radial = Assert.IsType<RadialSettingsControl>(host.Content);
                    var preview = (Viewbox)radial.FindName("PreviewViewbox");
                    // Windows may constrain the requested width to the desktop work area.
                    bool initiallyNarrow = window.ActualWidth < 1050;
                    if (initiallyNarrow)
                    {
                        Assert.Equal(Visibility.Collapsed, wheel.Visibility);
                        var showWheel = (Button)window.FindName("ShowRadialButton");
                        Assert.Equal(Visibility.Visible, showWheel.Visibility);
                        showWheel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    }
                    Assert.True(wheel.Visibility == Visibility.Visible, $"Initial width {window.ActualWidth}, wheel {wheel.Visibility}");
                    Assert.True(preview.MaxWidth > 0 && preview.MaxWidth <= wheel.ActualWidth);
                    var border = (Border)window.FindName("MainBorder");
                    var radialCard = (GroupBox)radial.FindName("SceneActionsGroup");
                    double actionTop = border.TranslatePoint(new Point(0, 0), window).Y;
                    double radialTop = radialCard.TranslatePoint(new Point(0, 0), window).Y;
                    if (!initiallyNarrow) Assert.InRange(Math.Abs(actionTop - radialTop), 0, 2);
                    var scroll = (ScrollViewer)window.FindName("ScrollViewer");
                    Assert.Equal(ScrollBarVisibility.Disabled, scroll.HorizontalScrollBarVisibility);
                    Assert.Equal(ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
                    var expand = (Button)window.FindName("ExpandRadialButton");
                    if (!initiallyNarrow)
                    {
                        expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    }
                    double cardBottom = radialCard.TranslatePoint(new Point(0, radialCard.ActualHeight), wheel).Y
                        + radialCard.Margin.Bottom;
                    Assert.True(cardBottom <= wheel.ActualHeight + 2, $"Card bottom {cardBottom}, viewport {wheel.ActualHeight}");
                    expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    // Pages must have a single scroll owner even when the last page
                    // contains focusable action buttons.
                    var pages = (ItemsControl)window.FindName("MainListView");
                    Assert.IsNotType<ListView>(pages);
                    Button? lastButton = null;
                    for (int i = 0; i < 8; i++)
                    {
                        var canvas = new Canvas { Width = 260, Height = 280 };
                        lastButton = new Button { Width = 40, Height = 40 };
                        Canvas.SetTop(lastButton, 220);
                        canvas.Children.Add(lastButton);
                        pages.Items.Add(canvas);
                    }
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    scroll.ScrollToBottom();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    double offset = scroll.VerticalOffset;
                    Assert.True(offset > 0);
                    lastButton!.BringIntoView();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.InRange(Math.Abs(scroll.VerticalOffset - offset), 0, 2);
                    window.Width = 850;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.True(wheel.Visibility == Visibility.Collapsed, $"Narrow width {window.ActualWidth}, wheel {wheel.Visibility}");
                    ((Button)window.FindName("ShowRadialButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.True(wheel.Visibility == Visibility.Visible, $"Expanded width {window.ActualWidth}, wheel {wheel.Visibility}");
                    Assert.Equal(Visibility.Collapsed, actions.Visibility);
                }
                catch (Exception ex) { failure = ex; }
                finally { window.Close(); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Check);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Action page layout failed: " + failure.Message, failure);
        });
    }
}
