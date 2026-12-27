using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Shortpad.Contracts.Models;
using Shortpad.Managers;
using Shortpad.Models;
using Shortpad.Plugins;
using Shortpad.Plugins.Marketplace;
using Shortpad.UI.Media;
using Shortpad.Windows.AddWindows;

namespace Shortpad.Views.Actions.Editors;

public partial class LoadPluginEditor : UserControl, IActionEditor
{
    private AddActionWindow? _addWindow;
    private string? _selectedPath;
    private int _inspectionVersion;
    private bool _initializing = true;

    public LoadPluginEditor(AddActionWindow addWindow)
    {
        _addWindow = addWindow;
        InitializeComponent();
    }

    public ActionType GetActionType() => ActionType.LoadPlugin;
    public string GetLocation() => _selectedPath ?? "";
    public string GetData1() => "";
    public string GetData2() => "";
    public string GetData3() => "";

    private void LoadPlugin_Loaded(object sender, RoutedEventArgs e)
    {
        if (_addWindow?.Choice == 0 && _addWindow.InitialActionData is { ActionType: ActionType.LoadPlugin } data)
        {
            if (!string.IsNullOrWhiteSpace(data.Title))
            {
                _addWindow.ButtonTitle.Visibility = Visibility.Visible;
                _addWindow.ButtonTitle.Text = data.Title;
            }
            _addWindow.TitleTextBox.Text = data.Title;
            _addWindow.DescriptionTextBox.Text = data.Description;
            _addWindow.UpdateTooltip();
            if (!string.IsNullOrEmpty(data.ImagePath))
            {
                _addWindow.SetButtonImage(data.ImagePath);
                _addWindow.iconPath = data.ImagePath;
            }
            TargetInput.Text = data.Location;
            _ = LoadPluginInfoAsync(data.Location, setDefaults: false);
        }
        _initializing = false;
    }

    private void CopyLocation(object sender, RoutedEventArgs e)
    {
        try
        {
            TargetInput.Text = ButtonManager.ProcessLocation(Clipboard.GetText());
            _ = LoadPluginInfoAsync(TargetInput.Text);
        }
        catch (Exception ex) { new ToastManager().Show("读取剪贴板失败：" + ex.Message, ToastType.Error); }
        TargetInput.IsMenuOpen = false;
    }

    private void SelectExtensionButton_Click(object sender, RoutedEventArgs e)
    {
        string? selected = PluginFileDialog.Select(Window.GetWindow(this));
        if (selected is null) return;
        TargetInput.Text = selected;
        _ = LoadPluginInfoAsync(selected);
    }

    private async Task LoadPluginInfoAsync(string path, bool setDefaults = true)
    {
        int version = ++_inspectionVersion;
        _selectedPath = null;
        _addWindow?.UpdateSaveAvailability(ActionType.LoadPlugin, "");
        try
        {
            var (installedPath, module) = await LocalPluginInspector.InspectAsync(path);
            if (version != _inspectionVersion || _addWindow is null) return;
            _selectedPath = installedPath;
            TargetInput.Text = installedPath;
            NameTextBlock.Text = module.Name;
            VersionTextBlock.Text = module.Version;
            AuthorTextBlock.Text = module.Author;
            DescriptionTextBlock.Text = module.Description;
            if (setDefaults)
            {
                _addWindow.TitleTextBox.Text = module.Name;
                _addWindow.DescriptionTextBox.Text = module.Description;
                _addWindow.UpdateTooltip();
                var icon = (System.Windows.Media.ImageSource)LucideIcons.Puzzle;
                if (module.Icon is { Length: > 0 and <= 4194304 } bytes)
                {
                    try { icon = PluginIconDecoder.Decode(bytes); }
                    catch (Exception) { }
                }
                string? iconPath = new IconManager().SaveIconToFile(icon);
                if (!string.IsNullOrEmpty(iconPath)) _addWindow.SetButtonImage(iconPath);
            }
            _addWindow.UpdateSaveAvailability(ActionType.LoadPlugin, installedPath);
        }
        catch (Exception ex)
        {
            if (version != _inspectionVersion || _addWindow is null) return;
            NameTextBlock.Text = VersionTextBlock.Text = AuthorTextBlock.Text = DescriptionTextBlock.Text = "未知";
            new ToastManager().Show("插件信息加载失败：" + ex.Message, ToastType.Error);
        }
    }

    private void LocationTextBox_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_initializing || _addWindow is null) return;
        double change = e.NewSize.Height - e.PreviousSize.Height;
        _addWindow.Height += change;
        var margin = Grid1.Margin;
        Grid1.Margin = new Thickness(0, margin.Top + change, 0, 0);
    }

    private void LocationTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_addWindow is null) return;
        if (!string.Equals(TargetInput.Text, _selectedPath, StringComparison.OrdinalIgnoreCase))
        {
            _selectedPath = null;
            _inspectionVersion++;
        }
        _addWindow.UpdateSaveAvailability(ActionType.LoadPlugin, GetLocation());
        Grid1.Visibility = string.IsNullOrWhiteSpace(TargetInput.Text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void TargetInput_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!TargetInput.IsKeyboardFocusWithin && _selectedPath is null && !string.IsNullOrWhiteSpace(TargetInput.Text))
            _ = LoadPluginInfoAsync(TargetInput.Text);
    }

    private void LoadPlugin_Unloaded(object sender, RoutedEventArgs e)
    {
        _inspectionVersion++;
        _selectedPath = null;
        _addWindow = null;
    }
}
