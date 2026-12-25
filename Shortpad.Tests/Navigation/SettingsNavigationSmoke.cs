using System.Windows;
using System.Windows.Controls;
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
