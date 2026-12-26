using System.Windows;
using System.Windows.Controls;
using Shortpad.Services.Mcp;

namespace Shortpad.Views.Settings.Integration.Mcp;

// A normal settings dialog. Selection alone never grants access.
internal sealed class McpTargetPicker : Window
{
    private readonly ListBox list = new() { MinHeight = 180, DisplayMemberPath = nameof(Row.Label) };
    internal McpTargetChoice? Selected => (list.SelectedItem as Row)?.Choice;
    private sealed record Row(McpTargetChoice Choice, string Label);

    internal McpTargetPicker(Window? owner, IReadOnlyList<McpTargetChoice> choices)
    {
        Owner = owner;
        Title = "选择 MCP 授权目标";
        Width = 460; Height = 380; MinWidth = 320; MinHeight = 250;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(16) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var ok = new Button { Content = "继续", MinWidth = 70, IsDefault = true, IsEnabled = false };
        var cancel = new Button { Content = "取消", MinWidth = 70, IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
        ok.Click += (_, _) => DialogResult = true;
        list.SelectionChanged += (_, _) => ok.IsEnabled = list.SelectedItem is not null;
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var hint = new TextBlock { Text = "选择目标后确认授权或撤销。权限仅在本次运行期间有效。", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(hint, Dock.Top); panel.Children.Add(hint);
        foreach (var choice in choices)
            list.Items.Add(new Row(choice, (McpWindowsTargets.HasGrant(choice.Kind, choice.Key) ? "[已授权] " : "") + choice.Name));
        panel.Children.Add(list); Content = panel;
    }
}
