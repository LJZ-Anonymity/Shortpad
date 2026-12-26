using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;
using System.Windows.Threading;
using Shortpad.Helpers.UI;
using Shortpad.Windows.ToolWindows;
using Shortpad.Windows.MainWindows;
using Shortpad.Views.Settings;
using Shortpad.Helpers.Platform;
using System.Reflection;
using Xunit;

namespace Shortpad.Tests.UI;

public sealed class SettingsControlLayoutTests
{
    [Fact]
    public void UsageAndVersionAreOnAboutPage()
    {
        Assert.StartsWith(System.IO.Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        WpfTestHost.Run(() =>
        {
            var window = new SettingWindow { Width = 863, Height = 600, Opacity = 0,
                ShowActivated = false, ShowInTaskbar = false };
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Check()
            {
                try
                {
                    window.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var navigate = typeof(SettingWindow).GetMethod("Navigate", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    var host = (ContentControl)window.FindName("PageHost");
                    navigate.Invoke(window, [SettingsPageId.About, false, true]);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var about = Assert.IsType<AboutShortpadControl>(host.Content);
                    Assert.NotEmpty(((Label)about.FindName("VersionLabel")).Content.ToString()!);
                    Assert.NotEqual("加载中……", ((TextBlock)about.FindName("TotalUsageTimeTextBlock")).Text);
                    Assert.NotEqual("加载中……", ((TextBlock)about.FindName("CurrentUsingTimeTextBlock")).Text);
                    var timer = (DispatcherTimer)typeof(AboutShortpadControl)
                        .GetField("_usageTimer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(about)!;
                    Assert.True(timer.IsEnabled);
                    navigate.Invoke(window, [SettingsPageId.Convention, false, true]);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Assert.False(timer.IsEnabled);
                }
                catch (Exception ex) { failure = ex; }
                finally { window.Close(); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Check);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("About page failed", failure);
        });
    }

    [Fact]
    public void BlacklistButtonsRemainAdjacentOnActualSettingsPage()
    {
        Assert.StartsWith(System.IO.Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        WpfTestHost.Run(() =>
        {
            var window = new SettingWindow { Width = 863, Height = 600, Opacity = 0,
                ShowActivated = false, ShowInTaskbar = false };
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Check()
            {
                try
                {
                    window.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    typeof(SettingWindow).GetMethod("Navigate", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .Invoke(window, [SettingsPageId.Blacklist, false, true]);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var host = (ContentControl)window.FindName("PageHost");
                    var page = Assert.IsType<BlacklistControl>(host.Content);
                    var add = (Button)page.FindName("BlacklistAddButton");
                    var unknown = (Button)page.FindName("UnknownProcessButton");
                    var directory = (Button)page.FindName("AddDirectoryButton");
                    // Also cover the state in which the unknown-process rule already exists.
                    foreach (var visibility in new[] { Visibility.Visible, Visibility.Collapsed })
                    {
                        unknown.Visibility = visibility;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        var previous = visibility == Visibility.Visible ? unknown : add;
                        var start = directory.TranslatePoint(new Point(), page);
                        var end = previous.TranslatePoint(new Point(previous.ActualWidth, 0), page);
                        Assert.True(start.X - end.X is >= 0 and <= 9,
                            $"gap={start.X - end.X}, visibility={visibility}, previous={previous.Name} " +
                            $"width={previous.Width}/{previous.ActualWidth}, end={end}, start={start}, " +
                            $"directoryWidth={directory.Width}/{directory.ActualWidth}, page={page.ActualWidth}");
                        Assert.InRange(Math.Abs(start.Y - end.Y), 0, 1);
                    }
                }
                catch (Exception ex) { failure = ex; }
                finally { window.Close(); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Check);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Blacklist button layout failed", failure);
        });
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }

    [Theory]
    [InlineData(false, 1.0)]
    [InlineData(true, 1.5)]
    [InlineData(false, 2.0)]
    public void PopupPositionSelectionReservesArrowOnFirstLayout(bool dark, double scale)
    {
        WpfTestHost.Run(() =>
        {
            AppThemeHelper.ApplyTheme(dark);
            var combo = new ComboBox { MinWidth = 132, SelectedIndex = 4 };
            foreach (string text in new[] { "系统默认", "跟随鼠标", "屏幕中心", "当前窗口中心", "上次弹出位置" })
                combo.Items.Add(new ComboBoxItem { Content = new TextBlock { Text = text, Margin = new Thickness(5, 0, 5, 0) } });
            combo.SelectedIndex = 4;
            var panel = new Grid { LayoutTransform = new ScaleTransform(scale, scale), Children = { combo } };
            var window = new Window { Content = panel, Opacity = 0, ShowActivated = false, ShowInTaskbar = false,
                Width = 400, Height = 160, Left = 100, Top = 100 };
            window.Show();
            try
            {
                window.UpdateLayout();
                var toggle = (ToggleButton)combo.Template.FindName("ToggleButton", combo);
                var arrow = (Path)toggle.Template.FindName("arrow", toggle);
                var presenter = Descendants<ContentPresenter>(toggle).First(p => p.Content != null);
                double contentRight = presenter.TranslatePoint(new Point(presenter.ActualWidth, 0), toggle).X;
                double arrowLeft = arrow.TranslatePoint(new Point(), toggle).X;
                Assert.True(contentRight < arrowLeft);
                Assert.True(presenter.ActualWidth > 0);
            }
            finally { window.Close(); AppThemeHelper.ApplyTheme(false); }
        });
    }

    [Theory]
    [InlineData(false, "是", MessageBoxResult.Yes)]
    [InlineData(true, "否", MessageBoxResult.No)]
    [InlineData(false, "取消", MessageBoxResult.Cancel)]
    [InlineData(true, "", MessageBoxResult.Cancel)]
    public void ConfirmationReturnsExpectedResult(bool dark, string click, MessageBoxResult expected)
    {
        WpfTestHost.Run(() =>
        {
            AppThemeHelper.ApplyTheme(dark);
            var dialog = new ThemeConfirmWindow(new string('长', 500), "确认", MessageBoxButton.YesNoCancel)
            { Opacity = 0, ShowActivated = false };
            dialog.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (click.Length == 0) { dialog.Close(); return; }
                var button = Descendants<Button>(dialog).Single(b => Equals(b.Content, click));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            try { dialog.ShowDialog(); Assert.Equal(expected, dialog.Result); }
            finally { AppThemeHelper.ApplyTheme(false); }
        });
    }
}
