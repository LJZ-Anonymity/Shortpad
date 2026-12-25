using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.IO;
using Shortpad.Database.Core;
using Shortpad.Database.SettingRepositories;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.UI;
using Shortpad.Windows.MainWindows;

namespace Shortpad.Tests.Navigation;

internal static class SettingsNavigationSmoke
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] is "--review" or "--review-smoke")
            return ReviewWindowHost.Run(args[0] == "--review-smoke");
        if (args.Length != 1 || args[0] != "--navigation-smoke") return 0;
        string root = Path.Combine(AppContext.BaseDirectory, "smoke-data");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "settings.ini"), "path=" + root);
        if (!string.Equals(Path.GetFullPath(AppPathHelper.AppDataRoot), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase))
            throw new Exception("Isolated data path rejected");
        var app = new global::Shortpad.App();
        app.InitializeComponent();
        AppThemeHelper.ApplyTheme(false);
        _ = SettingDatabase.WasCreatedThisRun;
        using (var db = SettingDatabase.OpenConnection())
        using (var cmd = db.CreateCommand())
        {
            cmd.CommandText = "UPDATE Convention SET RememberLastPage=1, LastPage=141";
            cmd.ExecuteNonQuery();
        }
        var window = new SettingWindow { Width = 863, Height = 600, WindowStartupLocation = WindowStartupLocation.Manual, Left = 10, Top = 10 };
        Exception? failure = null;
        window.Loaded += async (_, _) =>
        {
            try
            {
                async Task Wait() => await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                await Wait();
                var list = (ListBox)window.FindName("NavigationList");
                var search = (TextBox)window.FindName("SearchBox");
                var host = (ContentControl)window.FindName("PageHost");
                int Last() => ConventionRepository.GetAllConventions().Single().LastPage;
                if (Last() != 141 || host.Content?.GetType().Name != "BlacklistControl") throw new Exception("Restore failed");
                search.Text = "MCP";
                await Wait();
                if (Last() != 141 || host.Content?.GetType().Name != "BlacklistControl") throw new Exception("Search preview changed page");
                var mcp = list.Items.Cast<object>().Single(x => (string?)x.GetType().GetProperty("Title")?.GetValue(x) == "MCP");
                list.SelectedItem = mcp;
                await Wait();
                if (Last() != 211 || host.Content?.GetType().Name != "McpControl") throw new Exception("Navigation or persistence failed");
                search.Clear();
                await Wait();
                window.UpdateLayout();
                var dpi = VisualTreeHelper.GetDpi(window);
                var bmp = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth*dpi.DpiScaleX),
                    (int)Math.Ceiling(window.ActualHeight*dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                bmp.Render(window);
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bmp));
                using var file = File.Create(Path.Combine(AppContext.BaseDirectory, "settings-preview.png"));
                encoder.Save(file);
                var appearance = list.Items.Cast<object>().Single(x => (string?)x.GetType().GetProperty("Title")?.GetValue(x) == "外观");
                list.SelectedItem = appearance;
                await Wait();
                if (host.Content is not FrameworkElement page || page.GetType().Name != "AppearanceControl")
                    throw new Exception("Appearance navigation failed");
                var slider = (Slider)page.FindName("ButtonSizeSlider");
                foreach (bool dark in new[] { false, true })
                {
                    AppThemeHelper.ApplyTheme(dark);
                    await Wait();
                    window.UpdateLayout();
                    var background = ((SolidColorBrush)window.Background).Color;
                    if (background != (dark ? Color.FromRgb(32, 32, 32) : Color.FromRgb(247, 247, 247)))
                        throw new Exception("Settings background did not follow theme: " + background);
                    var pageDpi = VisualTreeHelper.GetDpi(window);
                    var pageBitmap = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * pageDpi.DpiScaleX),
                        (int)Math.Ceiling(window.ActualHeight * pageDpi.DpiScaleY), pageDpi.PixelsPerInchX, pageDpi.PixelsPerInchY, PixelFormats.Pbgra32);
                    pageBitmap.Render(window);
                    var pageEncoder = new PngBitmapEncoder();
                    pageEncoder.Frames.Add(BitmapFrame.Create(pageBitmap));
                    using (var image = File.Create(Path.Combine(AppContext.BaseDirectory, dark ? "appearance-dark.png" : "appearance-light.png")))
                        pageEncoder.Save(image);
                    double original = slider.Value;
                    slider.Value = (slider.Minimum + slider.Maximum) / 2;
                    await Wait();
                    var track = (Track)slider.Template.FindName("PART_Track", slider);
                    var center = track.Thumb.TranslatePoint(new Point(track.Thumb.ActualWidth / 2, 0), track).X;
                    if (Math.Abs(center - track.ActualWidth / 2) > 2)
                        throw new Exception($"Slider midpoint mismatch: {center}/{track.ActualWidth}");
                    double midpoint = slider.Value;
                    track.Thumb.RaiseEvent(new DragStartedEventArgs(0, 0));
                    track.Thumb.RaiseEvent(new DragDeltaEventArgs(10, 0));
                    track.Thumb.RaiseEvent(new DragCompletedEventArgs(10, 0, false));
                    if (slider.Value <= midpoint) throw new Exception("Slider drag did not change value");
                    double dragged = slider.Value;
                    Slider.IncreaseSmall.Execute(null, slider);
                    if (slider.Value <= dragged) throw new Exception("Slider keyboard command did not change value");
                    slider.Value = original;
                    await Wait();
                }
                AppThemeHelper.ApplyTheme(false);
                Console.WriteLine("PASS appearance light/dark, midpoint, drag events and keyboard command");
                using (var db = SettingDatabase.OpenConnection())
                using (var cmd = db.CreateCommand())
                {
                    cmd.CommandText = "UPDATE Convention SET RememberLastPage=0, LastPage=211";
                    cmd.ExecuteNonQuery();
                }
                var second = new SettingWindow { Width = 900, Height = 600 };
                second.Show();
                var secondHost = (ContentControl)second.FindName("PageHost");
                for (int i = 0; i < 50 && secondHost.Content == null; i++) await Task.Delay(100);
                if (secondHost.Content?.GetType().Name != "ConventionControl") throw new Exception("Disabled memory did not default");
                var secondList = (ListBox)second.FindName("NavigationList");
                secondList.SelectedItem = secondList.Items.Cast<object>().Single(x => (string?)x.GetType().GetProperty("Title")?.GetValue(x) == "黑名单");
                if (ConventionRepository.GetAllConventions().Single().LastPage != 211) throw new Exception("Disabled memory wrote a page");
                second.Close();
                Console.WriteLine("PASS restore, search preview, navigation, persistence, disabled memory; rendered " + bmp.PixelWidth + "x" + bmp.PixelHeight);
            }
            catch (Exception ex) { failure = ex; }
            finally { window.Close(); if (failure != null) Console.WriteLine(failure); Environment.Exit(failure == null ? 0 : 1); }
        };
        window.Show();
        Dispatcher.Run();
        if (failure != null) { Console.WriteLine(failure); return 1; }
        return 0;
    }
}
