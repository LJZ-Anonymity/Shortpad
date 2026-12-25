using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Path = System.Windows.Shapes.Path;
using System.Windows.Threading;
using Shortpad.Helpers.UI;
using Shortpad.Windows.ToolWindows;
using Xunit;

namespace Shortpad.Tests.UI;

public sealed class SettingsControlLayoutTests
{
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
