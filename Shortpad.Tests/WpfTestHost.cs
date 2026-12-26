using System.Windows;
using System.Windows.Threading;

namespace Shortpad.Tests;

/// <summary>
/// 所有 WPF 用例共享的常驻 STA 线程。
/// Application 是进程内单例，归第一个创建它的线程所有；此前每个用例各自起一个
/// 临时 STA 线程，第二个用例的新线程一访问 Application.Current 的资源就会抛
/// "另一个线程拥有该对象"（引入 BasedOn 隐式样式引用后必现）。
/// 固定一条线程 + Dispatcher 后，所有 UI 操作都在同一线程上执行。
/// </summary>
internal static class WpfTestHost
{
    private static readonly object _gate = new();
    private static readonly TaskCompletionSource<Dispatcher> _ready =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static Dispatcher? _dispatcher;

    /// <summary>
    /// 在共享 STA 线程上执行 action，并确保 Application 与样式字典已初始化。
    /// 异常会从 Dispatcher.Invoke 原样抛回调用线程。
    /// </summary>
    public static void Run(Action action)
    {
        EnsureStarted();
        _dispatcher!.Invoke(() =>
        {
            TestEnvironment.EnsureSettingsDatabase();
            EnsureApplicationResources();
            action();
        });
    }

    private static void EnsureStarted()
    {
        if (_dispatcher != null) return;

        lock (_gate)
        {
            if (_dispatcher != null) return;

            var thread = new Thread(() =>
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                _dispatcher = dispatcher;
                _ready.SetResult(dispatcher);
                Dispatcher.Run();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true; // 测试进程结束时随之退出
            thread.Start();
        }

        _ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// 窗口的 XAML 引用 App.xaml 合并的全局资源（如 RoundedTextBox），
    /// 测试进程里没有 Application，需要先补上这些字典，否则资源查找失败。
    /// 必须在共享 STA 线程上调用。
    /// </summary>
    private static void EnsureApplicationResources()
    {
        if (Application.Current != null) return;

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        // 与 App.xaml 的合并清单保持一致，缺一个都会让窗口 XAML 解析失败
        string[] dictionaries =
        {
            "Common/BaseStyles.xaml",
            "Expander/ExpanderStyles.xaml",
            "Common/ContextMenuStyles.xaml",
            "ComboBox/ComboBoxStyle.xaml",
            "ToggleButton/ToggleButton.xaml",
            "TextBlock/TextBlockStyles.xaml",
            "ScrollBar/ScrollBarStyle.xaml",
            "PasswordBox/PasswordBox.xaml",
            "ListView/ListViewStyles.xaml",
            "CheckBox/CheckBoxStyle.xaml",
            "GroupBox/GroupBoxStyle.xaml",
            "TextBox/TextBoxStyles.xaml",
            "ToolTip/TooltipStyle.xaml",
            "Canvas/CanvasStyles.xaml",
            "Button/ButtonStyles.xaml",
            "Settings/SettingsStyles.xaml",
            "Slider/SliderStyle.xaml",
            "Image/ImageStyles.xaml"
        };

        foreach (string relative in dictionaries)
        {
            app.Resources.MergedDictionaries.Add(
                (ResourceDictionary)Application.LoadComponent(
                    new Uri($"/Shortpad.UI;component/Styles/{relative}", UriKind.Relative)));
        }

        app.Resources["GlobalFontFamily"] = new System.Windows.Media.FontFamily("微软雅黑");
    }
}
