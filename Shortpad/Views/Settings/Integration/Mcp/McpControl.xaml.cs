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
        private void RestoreTypeDefaults_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            if (Shortpad.Windows.ToolWindows.ThemeConfirmWindow.Show(
                "将已启用的普通动作类型恢复为默认允许。新版中手动取消的动作仍保持禁用。旧版无法区分来源的禁用项会恢复允许。插件权限不变。",
                "恢复类型默认", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                _viewModel.RestoreEnabledTypeDefaults();
        }

        private void Consent_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || sender is not CheckBox box ||
                box.DataContext is not Shortpad.Services.Mcp.McpConsentItem item) return;
            bool enable = box.IsChecked == true;
            string risk = item.Type == Shortpad.Contracts.Models.ActionType.LoadPlugin && item.Fingerprint.Split('|') is { Length: 4 } parts
                ? $"\n插件 {parts[1]}\nSHA-256 {parts[2]}\n插件会以当前用户权限执行本地代码。" : "";
            if (enable && item.Type == Shortpad.Contracts.Models.ActionType.LoadPlugin &&
                Shortpad.Windows.ToolWindows.ThemeConfirmWindow.Show($"允许 AI 触发“{item.Name}”吗？{risk}", "确认单动作授权",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                box.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, item.Granted);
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
            if (_viewModel == null || sender is not CheckBox checkBox) return;
            if (checkBox.Tag is not string displayName || string.IsNullOrWhiteSpace(displayName)) return;
            bool enabled = checkBox.IsChecked == true;
            string extra = displayName == "加载插件" ? "\n将授权当前可验证的插件，恢复旧版未分类的禁用项。新版手动禁用项保留。插件以当前用户权限执行本地代码，更新后需重新确认。" : "";
            if (enabled && Shortpad.Windows.ToolWindows.ThemeConfirmWindow.Show(
                $"确定允许“{displayName}”吗？该类型的动作可能产生本地副作用。{extra}",
                "高危动作确认", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                checkBox.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                return;
            }
            if (enabled && displayName == "加载插件" && !_viewModel.AuthorizeNewVerifiedPlugins())
            {
                checkBox.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                return;
            }
            switch (displayName)
            {
                case "打开文件/文件夹": _viewModel.OpenFileEnabled = enabled; break;
                case "打开多个文件": _viewModel.OpenFilesEnabled = enabled; break;
                case "执行 URI 协议": _viewModel.OpenUriEnabled = enabled; break;
                case "加载插件": _viewModel.LoadPluginEnabled = enabled; break;
            }
            _viewModel.RefreshActionConsents();
        }

        private void ExternalExecution_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || sender is not CheckBox box) return;
            bool enabled = box.IsChecked == true;
            if (enabled && Shortpad.Windows.ToolWindows.ThemeConfirmWindow.Show(
                "允许本机 MCP 启动已识别的应用或切换现有窗口？仅对已验证目标生效。",
                "确认执行权限", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                box.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                return;
            }
            if (box.Tag as string == "application") _viewModel.ApplicationExecutionAllowed = enabled;
            else _viewModel.WindowExecutionAllowed = enabled;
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
