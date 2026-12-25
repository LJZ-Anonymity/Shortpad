using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Shortpad.Helpers.UI;

namespace Shortpad.Windows.ToolWindows;

// Scoped to MCP settings until other callers explicitly adopt it.
public sealed class ThemeConfirmWindow : Window
{
    private MessageBoxResult _result = MessageBoxResult.Cancel;

    internal MessageBoxResult Result => _result;

    internal ThemeConfirmWindow(string message, string title, MessageBoxButton buttons)
    {
        Title = title;
        Width = 420;
        MaxHeight = Math.Max(260, SystemParameters.WorkArea.Height * 0.8);
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "ComboBoxDropDownBackgroundBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        AppThemeHelper.AttachWindow(this);
        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = MaxHeight - 110 };
        scroll.Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        root.Children.Add(scroll);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        Grid.SetRow(actions, 1);
        root.Children.Add(actions);
        Button? safe = null;
        void Add(string label, MessageBoxResult result, bool isSafe)
        {
            var button = new Button { Content = label, MinWidth = 72, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(6, 0, 0, 0) };
            button.SetResourceReference(StyleProperty, "SettingsButton");
            button.Click += (_, _) => { _result = result; Close(); };
            actions.Children.Add(button);
            if (isSafe) safe = button;
        }
        if (buttons == MessageBoxButton.OK) Add("确定", MessageBoxResult.OK, true);
        else if (buttons == MessageBoxButton.OKCancel) { Add("确定", MessageBoxResult.OK, false); Add("取消", MessageBoxResult.Cancel, true); }
        else
        {
            Add("是", MessageBoxResult.Yes, false);
            Add("否", MessageBoxResult.No, buttons == MessageBoxButton.YesNo);
            if (buttons == MessageBoxButton.YesNoCancel) Add("取消", MessageBoxResult.Cancel, true);
        }
        Content = root;
        Loaded += (_, _) => { safe?.Focus(); if (safe != null) safe.IsDefault = true; };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Closing += (_, _) => { if (_result == MessageBoxResult.Cancel && buttons == MessageBoxButton.OK) _result = MessageBoxResult.OK; };
    }

    public static MessageBoxResult Show(string message, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        var show = () =>
        {
            var dialog = new ThemeConfirmWindow(message, title, buttons);
            var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
            if (owner != null && owner != dialog) dialog.Owner = owner;
            else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.ShowDialog();
            return dialog._result;
        };
        return Application.Current?.Dispatcher is { } dispatcher && !dispatcher.CheckAccess()
            ? dispatcher.Invoke(show) : show();
    }
}
