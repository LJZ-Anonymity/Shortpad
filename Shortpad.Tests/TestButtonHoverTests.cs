using Shortpad.Helpers.UI;
using Shortpad.UserControls.SettingWindow.BasicSettings;
using Shortpad.Windows.MainWindows;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Xunit;

namespace Shortpad.Tests;

[Collection(WpfCollection.Name)]
public sealed class TestButtonHoverTests
{
    [Fact]
    public void HoverEventsSetAndClearState_AndUnloadResetsIt()
    {
        WpfTestHost.Run(() =>
        {
            TestButtonHoverState.IsHovered = false;
            var window = new SettingWindow();
            try
            {
                var control = new OpenMainWindowControl(window);
                var button = Assert.IsType<Button>(control.FindName("TestButton"));

                button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
                {
                    RoutedEvent = UIElement.MouseEnterEvent
                });
                Assert.True(TestButtonHoverState.IsHovered);

                button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
                {
                    RoutedEvent = UIElement.MouseLeaveEvent
                });
                Assert.False(TestButtonHoverState.IsHovered);

                button.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0)
                {
                    RoutedEvent = UIElement.MouseEnterEvent
                });
                control.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                Assert.False(TestButtonHoverState.IsHovered);
            }
            finally
            {
                TestButtonHoverState.IsHovered = true;
                window.Close();
                Assert.False(TestButtonHoverState.IsHovered);
                TestButtonHoverState.IsHovered = false;
                Dispatcher.CurrentDispatcher.Invoke(
                    DispatcherPriority.ApplicationIdle, new Action(() => { }));
            }
        });
    }
}
