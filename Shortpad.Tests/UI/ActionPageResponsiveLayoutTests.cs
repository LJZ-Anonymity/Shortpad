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
                Width = 1200, Height = 800, Opacity = 0, ShowActivated = false, ShowInTaskbar = false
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
                    Assert.Equal(Visibility.Visible, wheel.Visibility);
                    Assert.True(preview.MaxWidth > 0 && preview.MaxWidth <= wheel.ActualWidth);
                    window.Width = 850;
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.Equal(Visibility.Collapsed, wheel.Visibility);
                    ((Button)window.FindName("ShowRadialButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.Equal(Visibility.Visible, wheel.Visibility);
                    Assert.Equal(Visibility.Collapsed, actions.Visibility);
                }
                catch (Exception ex) { failure = ex; }
                finally { window.Close(); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Check);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Action page layout failed", failure);
        });
    }
}
