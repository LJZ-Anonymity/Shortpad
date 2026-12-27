using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shortpad.Views.Settings;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(SharedDatabaseCollection.Name)]
public sealed class AppearanceChangeTests
{
    [Fact]
    public void SliderChangeAndReset_UpdateTheResetButton()
    {
        WpfTestHost.Run(() =>
        {
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Exercise()
            {
                SettingWindow? owner = null;
                AppearanceControl? page = null;
                try
                {
                    owner = new SettingWindow();
                    await owner._settingManager.CacheOriginalSettingsAsync();
                    page = new AppearanceControl(owner);
                    Assert.True(await page.Initialization.WaitAsync(TimeSpan.FromSeconds(30)));
                    var slider = (Slider)page.FindName("ButtonSizeSlider");
                    var reset = (Button)page.FindName("ResetAppearanceButton");
                    double original = slider.Value;
                    Assert.Equal(Visibility.Collapsed, reset.Visibility);
                    slider.Value = original < slider.Maximum ? original + 1 : original - 1;
                    var deadline = System.Diagnostics.Stopwatch.StartNew();
                    while (reset.Visibility != Visibility.Visible && deadline.Elapsed < TimeSpan.FromSeconds(10))
                        await Task.Delay(20);
                    Assert.Equal(Visibility.Visible, reset.Visibility);
                    reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Assert.Equal(Visibility.Collapsed, reset.Visibility);
                }
                catch (Exception ex) { failure = ex; }
                finally
                {
                    page?.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
                    owner?.Close();
                    frame.Continue = false;
                }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Exercise);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Appearance change failed", failure);
        });
    }
}
