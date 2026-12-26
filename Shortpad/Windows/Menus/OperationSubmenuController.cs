using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Shortpad.UI.UserControls;

namespace Shortpad.Windows.Menus;

internal sealed record OperationMenuEntry(string Label, ImageSource? Icon, RoutedEventHandler? Execute,
    OperationMenuEntry[]? Children = null, Func<bool>? IsChecked = null, bool ShowChildrenIndicator = true);

// Each level owns a Popup anchored to the actual parent button.
internal sealed class OperationSubmenuController : IDisposable
{
    private readonly Dictionary<Button, OperationMenuEntry[]> _roots = new();
    private readonly List<(Button Parent, Popup Popup, Grid Surface)> _levels = new();
    private readonly DispatcherTimer _close = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly bool _transparentForTest;

    internal OperationSubmenuController(bool transparentForTest = false)
    {
        _transparentForTest = transparentForTest;
        _close.Tick += (_, _) => CloseOutside();
    }

    internal void Register(Button parent, OperationMenuEntry[] entries)
    {
        _roots[parent] = entries;
        parent.PreviewKeyDown += KeyDown;
    }

    internal void Open(Button? parent, bool focus)
    {
        if (parent == null) return;
        _close.Stop();
        int existing = _levels.FindIndex(x => x.Parent == parent);
        if (existing >= 0)
        {
            CloseFrom(existing + 1);
            if (focus) FirstButton(_levels[existing].Surface)?.Focus();
            return;
        }
        var entries = _roots.GetValueOrDefault(parent) ?? parent.Tag as OperationMenuEntry[];
        if (entries == null) return;
        int ancestor = _levels.FindIndex(x => x.Surface.IsAncestorOf(parent));
        CloseFrom(ancestor + 1);
        var surface = new Grid { Opacity = _transparentForTest ? 0 : 1 };
        var shadow = new Border { Margin = new Thickness(5), CornerRadius = new CornerRadius(5) };
        shadow.SetResourceReference(Border.BackgroundProperty, "PopupSurfaceBrush");
        var stack = new StackPanel { MinWidth = 150, Margin = new Thickness(0, 3, 0, 3) };
        var border = new Border { Margin = new Thickness(5), CornerRadius = new CornerRadius(5), Child = stack };
        border.SetResourceReference(Border.BackgroundProperty, "PopupSurfaceBrush");
        surface.Children.Add(shadow);
        surface.Children.Add(border);
        foreach (var entry in entries)
        {
            var content = new Grid();
            if (entry.IsChecked != null)
            {
                var check = new CheckBox { IsChecked = entry.IsChecked(), IsHitTestVisible = false, Focusable = false,
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 0, 0) };
                content.Children.Add(check);
            }
            else if (entry.Icon != null)
            {
                var icon = new IconImage { Source = entry.Icon, Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 0) };
                icon.SetResourceReference(IconImage.ColorProperty, "ImageBrush");
                content.Children.Add(icon);
            }
            var label = new TextBlock { Text = entry.Label + (entry.Children != null && entry.ShowChildrenIndicator ? "  ›" : ""), Margin = new Thickness(30, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            content.Children.Add(label);
            var button = new Button { Content = content, Tag = entry.Children, HorizontalContentAlignment = HorizontalAlignment.Left };
            button.SetResourceReference(FrameworkElement.StyleProperty, "MenuButton");
            button.PreviewKeyDown += KeyDown;
            button.MouseEnter += (_, _) => { _close.Stop(); if (entry.Children != null) Open(button, false); else CloseFrom(ancestor + 2); };
            button.Click += (sender, args) => { if (entry.Children != null) Open(button, true); else entry.Execute?.Invoke(sender, args); };
            stack.Children.Add(button);
        }
        surface.MouseEnter += (_, _) => _close.Stop();
        surface.MouseLeave += (_, _) => ScheduleClose();
        // Placement callbacks may run before the first popup layout pass.
        surface.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        surface.Arrange(new Rect(surface.DesiredSize));
        var first = FirstButton(surface);
        double top = first?.TranslatePoint(new Point(), surface).Y ?? 0;
        double height = first?.DesiredSize.Height ?? parent.ActualHeight;
        var popup = new Popup
        {
            PlacementTarget = parent, Placement = PlacementMode.Right, AllowsTransparency = true, StaysOpen = true, Child = surface,
            VerticalOffset = (parent.ActualHeight - height) / 2 - top,
            HorizontalOffset = -5
        };
        _levels.Add((parent, popup, surface));
        popup.IsOpen = true;
        if (focus) surface.Dispatcher.BeginInvoke(new Action(() => FirstButton(surface)?.Focus()));
    }

    private static Button? FirstButton(Grid surface) =>
        ((surface.Children[1] as Border)?.Child as StackPanel)?.Children.OfType<Button>().FirstOrDefault();

    internal void ScheduleClose() { _close.Stop(); _close.Start(); }

    private void CloseOutside()
    {
        _close.Stop();
        for (int i = _levels.Count - 1; i >= 0; i--)
            if (_levels[i].Surface.IsMouseOver || _levels[i].Parent.IsMouseOver) { CloseFrom(i + 1); return; }
        CloseFrom(0);
    }

    private void KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Button button) return;
        if (e.Key == Key.Right) { Open(button, true); if (button.Tag is OperationMenuEntry[] || _roots.ContainsKey(button)) e.Handled = true; }
        else if (e.Key is Key.Left or Key.Escape && _levels.Count > 0)
        {
            int index = _levels.FindLastIndex(x => x.Surface.IsAncestorOf(button));
            if (index < 0) index = 0;
            var parent = _levels[index].Parent;
            CloseFrom(index);
            parent.Focus();
            e.Handled = true;
        }
        else if (e.Key is Key.Up or Key.Down && _levels.Count > 0)
        {
            int index = _levels.FindLastIndex(x => x.Surface.IsAncestorOf(button));
            if (index < 0) return;
            var buttons = ((Border)_levels[index].Surface.Children[1]).Child is StackPanel panel ? panel.Children.OfType<Button>().ToArray() : [];
            if (buttons.Length == 0) return;
            int current = Array.IndexOf(buttons, button);
            buttons[(current + (e.Key == Key.Down ? 1 : buttons.Length - 1)) % buttons.Length].Focus();
            e.Handled = true;
        }
    }

    private void CloseFrom(int index)
    {
        for (int i = _levels.Count - 1; i >= index; i--)
        {
            _levels[i].Popup.IsOpen = false;
            _levels.RemoveAt(i);
        }
    }

    internal void CloseAll() { _close.Stop(); CloseFrom(0); }
    public void Dispose() => CloseAll();
}
