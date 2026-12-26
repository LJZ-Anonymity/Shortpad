using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Windows.Controls;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows;
using Shortpad.Services.Mcp;

namespace Shortpad.Views.Settings.Integration.Mcp
{
    public partial class McpControl : UserControl
    {
        private static readonly Regex NonDigitRegex = new(@"[^0-9]+");
        private McpViewModel? _viewModel;
        private readonly HashSet<string> _confirmedDangerousActions = new(StringComparer.OrdinalIgnoreCase);
        private bool _syncingToken;
        private Window? _hostWindow;
        private bool _closingConfirmed;

        public McpControl()
        {
            InitializeComponent();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null)
            {
                _viewModel = new McpViewModel();
                _viewModel.PropertyChanged += ViewModel_PropertyChanged;
                DataContext = _viewModel;

                // 补一次令牌同步，防止 ViewModel 重建后空密码
                _syncingToken = true;
                TokenPasswordBox.Password = _viewModel.AccessToken;
                _syncingToken = false;
            }

            _hostWindow = Window.GetWindow(this);
            if (_hostWindow != null)
                _hostWindow.Closing += HostWindow_Closing;
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (_hostWindow != null)
            {
                _hostWindow.Closing -= HostWindow_Closing;
                _hostWindow = null;
            }

            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
                _ = _viewModel.DisposeAsync();
                _viewModel = null;
            }
        }

        private void HostWindow_Closing(object? sender, CancelEventArgs e)
        {
            if (_closingConfirmed || _viewModel == null) return;

            // 只有"停止态 + 有未保存配置改动"才提示
            if (!_viewModel.HasUnsavedConfigChanges || _viewModel.IsRunning) return;

            var result = Shortpad.Windows.ToolWindows.ThemeConfirmWindow.Show(
                "有未保存的配置改动（端口 / 令牌 / 局域网 / 速率）。\n\n" +
                "【是】保存并关闭\n【否】放弃改动并关闭\n【取消】返回继续编辑",
                "未保存的配置",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            switch (result)
            {
                case MessageBoxResult.Yes:
                    if (!_viewModel.SaveConfigWithoutStarting())
                    {
                        e.Cancel = true; // 保存失败（如端口格式错），阻止关闭
                        return;
                    }
                    _closingConfirmed = true;
                    break;
                case MessageBoxResult.No:
                    _closingConfirmed = true;
                    break;
                default:
                    e.Cancel = true;
                    return;
            }
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(McpViewModel.AccessToken) && !_syncingToken)
            {
                _syncingToken = true;
                TokenPasswordBox.Password = _viewModel?.AccessToken ?? string.Empty;
                _syncingToken = false;
            }
        }

        private void TokenPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            if (_syncingToken || _viewModel == null) return;
            _syncingToken = true;
            _viewModel.AccessToken = TokenPasswordBox.Password;
            _syncingToken = false;
        }

        private void Consent_Expanded(object sender, RoutedEventArgs e) => _viewModel?.RefreshActionConsents();
        private void RefreshConsent_Click(object sender, RoutedEventArgs e) => _viewModel?.RefreshActionConsents();

        private async void ApplicationTargets_Click(object sender, RoutedEventArgs e) => await ChooseTarget(McpExternalKind.Application);
        private async void WindowTargets_Click(object sender, RoutedEventArgs e) => await ChooseTarget(McpExternalKind.Window);

        private async Task ChooseTarget(McpExternalKind kind)
        {
            try
            {
                TargetStatus.Text = "正在读取目标列表…";
                var choices = await McpWindowsTargets.Choices(kind);
                if (!IsLoaded) return;
                var picker = new McpTargetPicker(Window.GetWindow(this), choices);
                if (picker.ShowDialog() != true || picker.Selected is not { } selected) { TargetStatus.Text = ""; return; }
                bool revoke = McpWindowsTargets.HasGrant(kind, selected.Key);
                var target = revoke ? null : await Task.Run(() => McpWindowsTargets.Read(kind, selected.Key));
                if (!revoke && target is null) { TargetStatus.Text = "目标已消失或无法验证。"; return; }
                string message = revoke ? $"撤销“{selected.Name}”的 MCP 权限吗？" :
                    $"允许本机 MCP {(kind == McpExternalKind.Application ? "启动应用" : "切换到窗口")}“{selected.Name}”吗？权限仅本次运行有效。";
                if (Shortpad.Windows.ToolWindows.ThemeConfirmWindow.Show(message, "确认目标权限", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes) { TargetStatus.Text = ""; return; }
                if (revoke) McpWindowsTargets.Revoke(kind, selected.Key);
                else McpWindowsTargets.SetGrant(target!, true);
                TargetStatus.Text = revoke ? "已撤销目标权限。" : "已授权目标。";
            }
            catch { TargetStatus.Text = "无法读取或验证目标，未修改权限。"; }
        }

        private void Consent_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || sender is not CheckBox box ||
                box.DataContext is not Shortpad.Services.Mcp.McpConsentItem item) return;
            bool enable = box.IsChecked == true;
            string risk = item.Type == Shortpad.Contracts.Models.ActionType.LoadPlugin && item.Fingerprint.Split('|') is { Length: 4 } parts
                ? $"\n插件 {parts[1]}\nSHA-256 {parts[2]}\n插件会以当前用户权限执行本地代码。" : "";
            if (enable && Shortpad.Windows.ToolWindows.ThemeConfirmWindow.Show($"允许 AI 触发“{item.Name}”吗？{risk}", "确认单动作授权",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                box.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                return;
            }
            if (!_viewModel.SetActionConsent(item, enable))
            {
                box.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, item.Granted);
                _viewModel.RefreshActionConsents();
            }
        }

        private void DangerousActionCheckBox_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not CheckBox { IsChecked: true } checkBox) return;
            if (checkBox.Tag is not string displayName || string.IsNullOrWhiteSpace(displayName)) return;

            if (_confirmedDangerousActions.Contains(displayName)) return;

            var result = Shortpad.Windows.ToolWindows.ThemeConfirmWindow.Show(
                $"“{displayName}”属于高危动作，开启后可能对本地文件或系统状态造成不可逆影响。\n\n确定要启用吗？",
                "高危动作确认",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                _confirmedDangerousActions.Add(displayName);
            }
            else
            {
                checkBox.IsChecked = false;
            }
        }

        private void DigitsOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = NonDigitRegex.IsMatch(e.Text);
        }

        private void DigitsOnly_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (e.DataObject.GetDataPresent(typeof(string)))
            {
                var text = e.DataObject.GetData(typeof(string)) as string ?? string.Empty;
                if (NonDigitRegex.IsMatch(text))
                {
                    e.CancelCommand();
                }
            }
            else
            {
                e.CancelCommand();
            }
        }
    }
}
