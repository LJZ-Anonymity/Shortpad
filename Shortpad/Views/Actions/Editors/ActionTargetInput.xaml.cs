using System.Windows.Controls;
using System.Windows;

namespace Shortpad.Views.Actions.Editors;

/// <summary>Shared target field; each editor supplies its own menu and validation.</summary>
public partial class ActionTargetInput : UserControl
{
    public ActionTargetInput()
    {
        InitializeComponent();
        InputBox.TextChanged += (_, _) => UpdateHint();
    }

    public string Text { get => InputBox.Text; set => InputBox.Text = value; }
    public string? Hint { get => HintLabel.Content as string; set { HintLabel.Content = value; UpdateHint(); } }
    public string ButtonText { get => (string)SelectButton.Content; set => SelectButton.Content = value; }
    public double InputWidth
    {
        get => InputBox.Width;
        set { InputBox.Width = value; SelectButton.Margin = new Thickness(value, 0, 0, 0); }
    }
    public double MaxInputHeight { get => InputBox.MaxHeight; set => InputBox.MaxHeight = value; }
    public ScrollBarVisibility InputScrollBar { get => InputBox.VerticalScrollBarVisibility; set => InputBox.VerticalScrollBarVisibility = value; }
    public double MenuHeight { get => MenuPopup.Height; set => MenuPopup.Height = value; }
    public UIElement? MenuContent { get => MenuPopup.Child; set => MenuPopup.Child = value; }
    public bool IsMenuOpen { get => MenuPopup.IsOpen; set => MenuPopup.IsOpen = value; }

    public event TextChangedEventHandler InputTextChanged
    {
        add => InputBox.TextChanged += value;
        remove => InputBox.TextChanged -= value;
    }
    public event SizeChangedEventHandler InputSizeChanged
    {
        add => InputBox.SizeChanged += value;
        remove => InputBox.SizeChanged -= value;
    }

    private void OpenMenu(object sender, RoutedEventArgs e) => MenuPopup.IsOpen = true;
    private void UpdateHint() => HintLabel.Visibility =
        !string.IsNullOrEmpty(Hint) && string.IsNullOrEmpty(InputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
}