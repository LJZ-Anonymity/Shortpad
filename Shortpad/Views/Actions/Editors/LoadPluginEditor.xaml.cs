using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Shortpad.Contracts.Models;
using Shortpad.Contracts.Plugins;
using Shortpad.Managers;
using Shortpad.Models;
using Shortpad.Plugins;
using Shortpad.Plugins.Marketplace;
using Shortpad.UI.Media;
using Shortpad.Windows.AddWindows;

namespace Shortpad.Views.Actions.Editors;

/// <summary>加载插件动作的编辑界面：校验插件路径、选择导出的动作并填写参数。</summary>
public partial class LoadPluginEditor : UserControl, IActionEditor
{
    private AddActionWindow? _addWindow;
    private string? _selectedPath;
    private int _inspectionVersion;
    private bool _initializing = true;
    private sealed record ActionOption(string Id, string Name, string? Hint, PluginActionDefinition? Definition = null);

    public LoadPluginEditor(AddActionWindow addWindow)
    {
        _addWindow = addWindow;
        InitializeComponent();
    }

    public ActionType GetActionType() => ActionType.LoadPlugin;
    public string GetLocation() => _selectedPath ?? "";
    public string GetData1() => (PluginActionBox.SelectedItem as ActionOption)?.Id ?? "";
    public string GetData2() => string.IsNullOrEmpty(GetData1()) ? "" : PluginArgument.Text;
    public string GetData3() => "";

    private void LoadPlugin_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_initializing) return;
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
        // 校验可能较慢且会被连续输入触发多次，版本号用于丢弃过期结果。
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
            var options = new List<ActionOption> { new("", "激活插件", null) };
            if (module.Actions is not null)
                options.AddRange(module.Actions.Select(a => new ActionOption(a.Id, a.Name, a.ArgumentHint, a)));
            var initial = !setDefaults ? _addWindow.InitialActionData : null;
            string wanted = initial?.Data1 ?? "";
            if (!string.IsNullOrEmpty(wanted) && options.All(a => a.Id != wanted))
            {
                // 原动作已不存在时不再保留旧的已校验路径，强制用户重新选择。
                _selectedPath = null;
                ActionOptions.Visibility = Visibility.Collapsed;
                _addWindow.UpdateSaveAvailability(ActionType.LoadPlugin, "");
                new ToastManager().Show("原插件操作已不存在，请重新选择插件。", ToastType.Warning);
                return;
            }
            PluginActionBox.ItemsSource = options;
            PluginActionBox.SelectedItem = options.First(a => a.Id == wanted);
            PluginArgument.Text = initial?.Data2 ?? (PluginActionBox.SelectedItem as ActionOption)?.Definition?.Parameter?.DefaultValue ?? "";
            ActionOptions.Visibility = options.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (setDefaults)
            {
                // 首次选择插件时自动填充标题、说明与插件图标，图标解码失败则退回默认拼图图标。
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
            RefreshArgumentValidation();
        }
        catch (Exception ex)
        {
            if (version != _inspectionVersion || _addWindow is null) return;
            NameTextBlock.Text = VersionTextBlock.Text = AuthorTextBlock.Text = DescriptionTextBlock.Text = "未知";
            new ToastManager().Show("插件信息加载失败：" + ex.Message, ToastType.Error);
        }
    }

    private void PluginActionChanged(object sender, SelectionChangedEventArgs e)
    {
        var option = PluginActionBox?.SelectedItem as ActionOption;
        if (PluginArgument == null || ArgumentHint == null) return;
        var p = option?.Definition?.Parameter;
        PluginArgument.Visibility = p != null || !string.IsNullOrEmpty(option?.Hint) ? Visibility.Visible : Visibility.Collapsed;
        // A newly selected action receives its own default, never the previous action's argument.
        PluginArgument.Text = p?.DefaultValue ?? "";
        var detail = p?.Kind switch
        {
            PluginActionParameterKind.Boolean => "true / false",
            PluginActionParameterKind.Integer => $"整数 ({p.Minimum?.ToString() ?? "不限"} ~ {p.Maximum?.ToString() ?? "不限"})",
            PluginActionParameterKind.Choice => string.Join(" / ", p.Choices ?? []),
            PluginActionParameterKind.Text => "文本",
            _ => ""
        };
        ArgumentHint.Text = string.Join(" · ", new[] { option?.Hint ?? "", detail, p?.Required == true ? "必填" : "" }
            .Where(x => x.Length > 0));
        RefreshArgumentValidation();
    }

    private void PluginArgumentChanged(object sender, TextChangedEventArgs e) => RefreshArgumentValidation();

    internal bool IsArgumentValid()
    {
        var definition = (PluginActionBox?.SelectedItem as ActionOption)?.Definition;
        return definition is null || PluginActionDispatcher.IsArgumentValid(definition, PluginArgument?.Text);
    }

    private void RefreshArgumentValidation()
    {
        if (_addWindow == null || PluginArgument == null || ArgumentValidation == null) return;
        bool valid = IsArgumentValid();
        ArgumentValidation.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
        _addWindow.UpdateSaveAvailability(ActionType.LoadPlugin, valid ? _selectedPath : null);
    }

    private void LocationTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_addWindow is null) return;
        // 路径被手动改动后，之前的校验结果与异步检查都已不可信。
        if (!string.Equals(TargetInput.Text, _selectedPath, StringComparison.OrdinalIgnoreCase))
        {
            _selectedPath = null;
            _inspectionVersion++;
        }
        RefreshArgumentValidation();
        Grid1.Visibility = string.IsNullOrWhiteSpace(TargetInput.Text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void TargetInput_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!TargetInput.IsKeyboardFocusWithin && _selectedPath is null && !string.IsNullOrWhiteSpace(TargetInput.Text))
            _ = LoadPluginInfoAsync(TargetInput.Text);
    }

    private void LoadPlugin_Unloaded(object sender, RoutedEventArgs e)
    {
        // 控件卸载后忽略尚未返回的检查结果。
        _inspectionVersion++;
    }
}
