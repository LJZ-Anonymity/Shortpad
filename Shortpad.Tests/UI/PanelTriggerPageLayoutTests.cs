using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.UI;
using Shortpad.Views.Settings;
using Shortpad.Windows.MainWindows;
using Xunit;
using Path = System.Windows.Shapes.Path;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class PanelTriggerPageLayoutTests
{
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T item) yield return item;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }

    [Fact]
    public void ActualSettingsPage_FirstRenderAndDropdownKeepFullText()
    {
        Assert.StartsWith(System.IO.Path.GetTempPath(), AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        WpfTestHost.Run(() =>
        {
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Run()
            {
                var window = new SettingWindow { Width = 863, Height = 600, Opacity = 0, ShowActivated = false,
                    ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 20, Top = 20 };
                async Task LayoutPass() => await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                try
                {
                    window.Show();
                    await LayoutPass();
                    var navigate = typeof(SettingWindow).GetMethod("Navigate", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    foreach (bool dark in new[] { false, true })
                    foreach (int index in Enumerable.Range(0, 5))
                    {
                        AppThemeHelper.ApplyTheme(dark);
                        window._settingManager.openMainWindowConditions.WindowStartupLocation = index;
                        navigate.Invoke(window, [SettingsPageId.PanelTriggers, false, true]);
                        var host = (ContentControl)window.FindName("PageHost");
                        var page = Assert.IsType<OpenMainWindowControl>(host.Content);
                        var combo = (ComboBox)page.FindName("WindowStartupLocationComboBox");
                        await LayoutPass();
                        Assert.Equal(index, combo.SelectedIndex);
                        Assert.IsType<string>(combo.SelectionBoxItem);
                        var toggle = (ToggleButton)combo.Template.FindName("ToggleButton", combo);
                        var arrow = (Path)toggle.Template.FindName("arrow", toggle);
                        var text = Descendants<TextBlock>(toggle).First(t => t.Text == (string)combo.SelectedItem);
                        var glyph = new FormattedText(text.Text, CultureInfo.CurrentUICulture, text.FlowDirection,
                            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
                            text.FontSize, text.Foreground, VisualTreeHelper.GetDpi(text).PixelsPerDip);
                        Assert.True(text.ActualWidth + 1 >= glyph.WidthIncludingTrailingWhitespace,
                            $"Clipped text {index}: {text.ActualWidth}/{glyph.Width}");
                        Assert.True(text.TranslatePoint(new Point(text.ActualWidth, 0), toggle).X <= arrow.TranslatePoint(new Point(), toggle).X);
                        var clip = LayoutInformation.GetLayoutClip(text);
                        Assert.True(clip == null || clip.Bounds.Width + 1 >= text.ActualWidth);
                        double width = combo.ActualWidth, height = combo.ActualHeight;
                        if (!dark && index == 4)
                        {
                            string path = System.IO.Path.Combine(AppContext.BaseDirectory, "shortpad-panel-trigger-first-frame.png");
                            var dpi = VisualTreeHelper.GetDpi(window);
                            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * dpi.DpiScaleX),
                                (int)Math.Ceiling(window.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                            bitmap.Render((Visual)window.Content);
                            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                            using var file = File.Create(path); encoder.Save(file);
                        }
                        combo.IsDropDownOpen = true;
                        await LayoutPass();
                        combo.IsDropDownOpen = false;
                        await LayoutPass();
                        Assert.Equal(width, combo.ActualWidth, 1);
                        Assert.Equal(height, combo.ActualHeight, 1);
                        // The same instance may be detached and attached again.
                        host.Content = null;
                        host.Content = page;
                        await LayoutPass();
                        combo.SelectedIndex = (index + 1) % 5;
                        Assert.Equal((index + 1) % 5, window._settingManager.openMainWindowConditions.WindowStartupLocation);
                    }
                }
                catch (Exception ex) { failure = ex; }
                finally { window.Close(); AppThemeHelper.ApplyTheme(false); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Run);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Actual panel trigger page failed", failure);
        });
    }
}
