using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shortpad.Contracts.Models;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.UI;
using Shortpad.Services.Search;
using Shortpad.Windows.MainWindows;

namespace Shortpad.Tests.Navigation;

// Interactive isolated review entry. This host never calls App.OnStartup.
internal static class ReviewWindowHost
{
    internal static int Run(bool smoke)
    {
        string root = AppPathHelper.AppDataRoot;
        string parent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ShortpadReview")) + Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(root).StartsWith(parent, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Review data isolation failed.");
        WpfTestHost.EnsureApplicationResources();
        AppThemeHelper.ApplyTheme(false);
        var app = Application.Current;
        var shell = new Window { Title = "Shortpad 隔离验收", Width = 360, Height = 220,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Opacity = smoke ? 0 : 1 };
        app.ShutdownMode = ShutdownMode.OnMainWindowClose;
        app.MainWindow = shell;
        var panel = new StackPanel { Margin = new Thickness(16) };
        shell.Content = panel;
        panel.Children.Add(new TextBlock { Text = "隔离数据 · 无全局钩子 · 动作只预览", Margin = new Thickness(0, 0, 0, 12) });

        SettingWindow Settings()
        {
            var window = new SettingWindow { Opacity = smoke ? 0 : 1, ShowActivated = !smoke };
            ((FrameworkElement)window.FindName("SettingsFooter")).IsEnabled = false;
            var host = (ContentControl)window.FindName("PageHost");
            var descriptor = DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(ContentControl));
            EventHandler changed = (_, _) =>
            {
                if (host.Content is FrameworkElement page)
                    page.IsEnabled = page.GetType().Name is "OpenMainWindowControl" or "AppearanceControl";
            };
            descriptor.AddValueChanged(host, changed);
            window.Closed += (_, _) => descriptor.RemoveValueChanged(host, changed);
            return window;
        }

        SearchWindow Search()
        {
            var actions = Enumerable.Range(1, 15).Select(i =>
                (new ButtonData { ButtonID = i, Title = $"验收动作 {i}", ActionType = ActionType.OpenFile }, "review")).ToList();
            var service = new WindowsSearchService((query, token) =>
            {
                token.ThrowIfCancellationRequested();
                return actions.Where(a => a.Item1.Title.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            }, () => [new("验收应用", "review", false)], _ => []);
            return new SearchWindow((_, _) => [], (_, _) => Task.CompletedTask, (_, _) => { }, _ => { },
                false, service, _ => Task.CompletedTask, previewOnly: true)
                { Opacity = smoke ? 0 : 1, ShowActivated = !smoke };
        }
        void Add(string label, Action action)
        {
            var button = new Button { Content = label, Margin = new Thickness(0, 3, 0, 3), Height = 30 };
            button.Click += (_, _) => action();
            panel.Children.Add(button);
        }
        Add("设置页面", () => Settings().Show());
        Add("搜索窗口", () => Search().Show());
        Add("切换亮暗主题", () => { dark = !dark; AppThemeHelper.ApplyTheme(dark); });
        if (smoke)
        {
            shell.Loaded += async (_, _) =>
            {
                try
                {
                    var settings = Settings();
                    settings.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    settings.Close();
                    var search = Search();
                    search.Show();
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    ((TextBox)search.FindName("SearchBox")).Text = "验收";
                    await Task.Delay(250);
                    var results = (StackPanel)search.FindName("stackPanel");
                    if (results.Children.OfType<Button>().Count(b => b.Tag is Tuple<string, ButtonData>) != 15)
                        throw new Exception("Review search did not publish 15 results.");
                    search.Close();
                    File.WriteAllText(Path.Combine(root, "smoke-result.txt"), "PASS: settings and search opened and closed.");
                    app.Shutdown(0);
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(root, "smoke-result.txt"), ex.ToString());
                    app.Shutdown(1);
                }
            };
        }
        return app.Run(shell);
    }
    private static bool dark;
}
