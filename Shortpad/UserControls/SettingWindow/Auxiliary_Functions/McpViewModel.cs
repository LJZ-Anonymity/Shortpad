using Shortpad.Database.SettingRepositories;
using System.Runtime.CompilerServices;
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Collections.Generic;
using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;
using System.Threading.Tasks;
using Shortpad.Contracts.Mcp;
using System.ComponentModel;
using System.Windows.Input;
using System.Windows.Media;
using System.Collections;
using Shortpad.Managers;
using System.Text.Json;
using System.Net.Http;
using System.Windows;
using Shortpad.Mcp;
using System.Linq;
using System;

namespace Shortpad.UserControls.SettingWindow.Auxiliary_Functions
{
    public class McpViewModel : INotifyPropertyChanged, INotifyDataErrorInfo, IAsyncDisposable
    {
        private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(3) };
        private readonly Dictionary<string, List<string>> _errors = new();
        private readonly McpServerManager _serverManager;

        public McpViewModel()
        {
            ActionOptions = new ObservableCollection<McpActionOption>
            {
                new(ActionType.OpenFile, "打开文件/文件夹",
                    "允许 MCP 触发打开本地文件或文件夹（支持多路径、窗口状态与管理员选项）。",
                    isDangerous: true, isChecked: true),
                new(ActionType.OpenWebsite, "打开网页",
                    "允许 MCP 使用默认或指定浏览器打开网页链接。",
                    isDangerous: false, isChecked: true),
                new(ActionType.OpenFiles, "打开多个文件",
                    "允许 MCP 批量打开多个本地文件。",
                    isDangerous: true, isChecked: false),
                new(ActionType.OpenUwpApp, "打开 UWP 应用",
                    "允许 MCP 启动已安装的 UWP 应用。",
                    isDangerous: false, isChecked: true),
                new(ActionType.OpenUri, "执行 URI 协议",
                    "允许 MCP 调用外部协议命令（如 weixin://、steam:// 等）。",
                    isDangerous: true, isChecked: false)
            };

            RecentCallLogs = new ObservableCollection<McpCallLogItem>();

            var actionService = new McpActionService(
                isActionAllowed: IsActionTypeAllowed,
                onCallLogged: AddCallLog);

            _serverManager = McpServerManager.Instance;
            _serverManager.ConfigureActionService(actionService);

            SaveAndApplyCommand = new RelayCommand(async () => await SaveAndApplyAsync(), () => !HasErrors);
            RestartCommand = new RelayCommand(async () => await RestartServiceAsync(), () => IsEnabled && !HasErrors);
            CopyEndpointCommand = new RelayCommand(() => CopyToClipboard(EndpointUrl));
            TestConnectionCommand = new RelayCommand(async () => await TestConnectionAsync());
            DisableAllActionsCommand = new RelayCommand(DisableAllActions);
            CopyClientConfigCommand = new RelayCommand(() => CopyToClipboard(ClientConfigJson));
            GenerateTokenCommand = new RelayCommand(GenerateRandomToken);
            ResetAdvancedSettingsCommand = new RelayCommand(ResetAdvancedSettings);
            ClearCallLogsCommand = new RelayCommand(() => RecentCallLogs.Clear());

            LoadFromDatabase();
            ValidatePort();
            RefreshLanWarning();
            RefreshClientConfigJson();
            SyncServerState();
        }

        private bool IsActionTypeAllowed(ActionType actionType)
        {
            var option = ActionOptions.FirstOrDefault(o => o.ActionType == actionType);
            return option?.IsChecked ?? false;
        }

        private void LoadFromDatabase()
        {
            try
            {
                var record = McpSettingsRepository.GetSettings();
                _isEnabled = record.IsEnabled;
                _port = record.Port.ToString();
                _allowLanAccess = record.AllowLanAccess;
                _accessToken = record.AccessToken ?? string.Empty;
                _rateLimitPerMinute = record.RateLimitPerMinute.ToString();

                var allowedSet = record.AllowedActionTypes ?? new HashSet<ActionType>();
                foreach (var option in ActionOptions)
                {
                    option.IsChecked = allowedSet.Contains(option.ActionType);
                }

                OnPropertyChanged(nameof(IsEnabled));
                OnPropertyChanged(nameof(Port));
                OnPropertyChanged(nameof(AllowLanAccess));
                OnPropertyChanged(nameof(AccessToken));
                OnPropertyChanged(nameof(RateLimitPerMinute));
            }
            catch (Exception ex)
            {
                LastError = $"读取 MCP 设置失败：{ex.Message}";
            }
        }

        private McpSettingsRecord BuildSettingsRecord()
        {
            int.TryParse(Port, out int portNum);
            int.TryParse(RateLimitPerMinute, out int rateLimit);
            var allowedActionTypes = ActionOptions
                .Where(a => a.IsChecked)
                .Select(a => a.ActionType)
                .ToHashSet();

            return new McpSettingsRecord
            {
                Id = 1,
                IsEnabled = IsEnabled,
                Port = portNum is >= 1024 and <= 65535 ? portNum : 37125,
                AllowLanAccess = AllowLanAccess,
                AccessToken = AccessToken ?? string.Empty,
                RateLimitPerMinute = Math.Max(0, rateLimit),
                AllowedActionTypes = allowedActionTypes
            };
        }

        #region 服务器控制属性

        private bool _isEnabled;
        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                if (!SetProperty(ref _isEnabled, value))
                    return;

                if (value && AllowLanAccess && string.IsNullOrWhiteSpace(AccessToken))
                {
                    var res = MessageBox.Show(
                        "当前已开启「允许局域网访问」，但尚未设置访问令牌（Bearer Token）。\n同局域网设备可直接调用 Shortpad 动作，存在安全风险。\n\n是否仍要启用？",
                        "局域网无令牌安全警告",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (res != MessageBoxResult.Yes)
                    {
                        _isEnabled = false;
                        OnPropertyChanged();
                        return;
                    }
                }

                CommandManager.InvalidateRequerySuggested();
            }
        }

        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            private set
            {
                if (SetProperty(ref _isRunning, value))
                {
                    OnPropertyChanged(nameof(IsNotRunning));
                }
            }
        }

        public bool IsNotRunning => !IsRunning;

        private string _statusText = "已停止";
        public string StatusText
        {
            get => _statusText;
            private set => SetProperty(ref _statusText, value);
        }

        private Brush _statusBrush = Brushes.Gray;
        public Brush StatusBrush
        {
            get => _statusBrush;
            private set => SetProperty(ref _statusBrush, value);
        }

        private string _port = "37125";
        public string Port
        {
            get => _port;
            set
            {
                if (SetProperty(ref _port, value))
                {
                    ValidatePort();
                    OnPropertyChanged(nameof(EndpointUrl));
                    RefreshClientConfigJson();
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        private string _portValidationMessage = string.Empty;
        public string PortValidationMessage
        {
            get => _portValidationMessage;
            private set => SetProperty(ref _portValidationMessage, value);
        }

        private bool _hasPortError;
        public bool HasPortError
        {
            get => _hasPortError;
            private set => SetProperty(ref _hasPortError, value);
        }

        public string EndpointUrl
        {
            get
            {
                var host = AllowLanAccess ? "0.0.0.0" : "127.0.0.1";
                return $"http://{host}:{Port}/mcp";
            }
        }

        private string _lastError = string.Empty;
        public string LastError
        {
            get => _lastError;
            set
            {
                if (SetProperty(ref _lastError, value))
                {
                    OnPropertyChanged(nameof(HasError));
                }
            }
        }

        public bool HasError => !string.IsNullOrWhiteSpace(LastError);

        #endregion

        #region 动作权限 & 日志

        public ObservableCollection<McpActionOption> ActionOptions { get; }
        public ObservableCollection<McpCallLogItem> RecentCallLogs { get; }

        #endregion

        #region 客户端接入 & 高级选项

        private bool _allowLanAccess;
        public bool AllowLanAccess
        {
            get => _allowLanAccess;
            set
            {
                if (SetProperty(ref _allowLanAccess, value))
                {
                    RefreshLanWarning();
                    OnPropertyChanged(nameof(EndpointUrl));
                    RefreshClientConfigJson();
                }
            }
        }

        private bool _lanWarningVisible;
        public bool LanWarningVisible
        {
            get => _lanWarningVisible;
            private set => SetProperty(ref _lanWarningVisible, value);
        }

        private string _lanWarningText = string.Empty;
        public string LanWarningText
        {
            get => _lanWarningText;
            private set => SetProperty(ref _lanWarningText, value);
        }

        private string _accessToken = string.Empty;
        public string AccessToken
        {
            get => _accessToken;
            set
            {
                if (SetProperty(ref _accessToken, value))
                {
                    RefreshLanWarning();
                    RefreshClientConfigJson();
                }
            }
        }

        private bool _isTokenPlainText;
        public bool IsTokenPlainText
        {
            get => _isTokenPlainText;
            set
            {
                if (SetProperty(ref _isTokenPlainText, value))
                {
                    OnPropertyChanged(nameof(IsTokenMasked));
                }
            }
        }

        public bool IsTokenMasked => !IsTokenPlainText;

        private string _rateLimitPerMinute = "60";
        public string RateLimitPerMinute
        {
            get => _rateLimitPerMinute;
            set
            {
                var normalized = string.IsNullOrWhiteSpace(value) ? "0" : value.Trim();
                SetProperty(ref _rateLimitPerMinute, normalized);
            }
        }

        private string _clientConfigJson = string.Empty;
        public string ClientConfigJson
        {
            get => _clientConfigJson;
            private set => SetProperty(ref _clientConfigJson, value);
        }

        #endregion

        #region 命令定义

        public ICommand SaveAndApplyCommand { get; }
        public ICommand RestartCommand { get; }
        public ICommand CopyEndpointCommand { get; }
        public ICommand TestConnectionCommand { get; }
        public ICommand DisableAllActionsCommand { get; }
        public ICommand CopyClientConfigCommand { get; }
        public ICommand GenerateTokenCommand { get; }
        public ICommand ResetAdvancedSettingsCommand { get; }
        public ICommand ClearCallLogsCommand { get; }

        private async Task SaveAndApplyAsync()
        {
            ValidatePort();
            if (HasErrors) return;

            // 每次应用最新配置前，确保动作权限与日志回调已绑定到当前 ViewModel
            var actionService = new McpActionService(
                isActionAllowed: IsActionTypeAllowed,
                onCallLogged: AddCallLog);
            _serverManager.ConfigureActionService(actionService);

            var record = BuildSettingsRecord();
            McpSettingsRepository.SaveSettings(record);

            if (record.IsEnabled)
            {
                await RestartServiceAsync();
            }
            else
            {
                await _serverManager.StopAsync();
                SyncServerState();
                MessageBox.Show("MCP 设置已保存，服务已停止。", "MCP 设置", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private async Task RestartServiceAsync()
        {
            ValidatePort();
            if (HasErrors) return;

            var record = BuildSettingsRecord();
            var options = new McpServerOptions(
                Port: record.Port,
                AllowLanAccess: record.AllowLanAccess,
                AccessToken: record.AccessToken,
                RateLimitPerMinute: record.RateLimitPerMinute);

            try
            {
                await _serverManager.StopAsync();
                await _serverManager.StartAsync(options);
                SyncServerState();
                AddCallLog("system.restart", "成功", $"服务已在 {EndpointUrl} 启动");
            }
            catch (Exception ex)
            {
                SyncServerState();
                LastError = ex.Message;
                AddCallLog("system.restart", "失败", ex.Message);
                MessageBox.Show($"MCP 服务启动失败：\n{ex.Message}", "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task TestConnectionAsync()
        {
            if (!_serverManager.IsRunning)
            {
                MessageBox.Show("MCP 服务当前未启动，请先启用服务。", "测试连接", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int.TryParse(Port, out int portNum);
            var probeUrl = $"http://127.0.0.1:{(portNum > 0 ? portNum : 37125)}/mcp";

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, probeUrl);
                if (!string.IsNullOrWhiteSpace(AccessToken))
                {
                    req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AccessToken.Trim());
                }

                using var resp = await SharedHttpClient.SendAsync(req);
                MessageBox.Show(
                    $"端点可达（HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}）。\n地址：{probeUrl}",
                    "测试连接",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                AddCallLog("system.ping", "成功", $"HTTP {(int)resp.StatusCode}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"连接失败：{ex.Message}", "测试连接", MessageBoxButton.OK, MessageBoxImage.Warning);
                AddCallLog("system.ping", "失败", ex.Message);
            }
        }

        private void DisableAllActions()
        {
            foreach (var action in ActionOptions)
            {
                action.IsChecked = false;
            }
        }

        private void GenerateRandomToken()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(24);
            AccessToken = "sp_" + Convert.ToHexString(bytes).ToLowerInvariant();
            IsTokenPlainText = true;
        }

        private void ResetAdvancedSettings()
        {
            if (_serverManager.IsRunning)
            {
                MessageBox.Show("请先停止 MCP 服务后再恢复默认设置。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Port = "37125";
            AllowLanAccess = false;
            AccessToken = string.Empty;
            RateLimitPerMinute = "60";
        }

        #endregion

        #region 内部辅助方法

        private void ValidatePort()
        {
            _errors.Remove(nameof(Port));
            HasPortError = false;
            PortValidationMessage = string.Empty;

            if (!int.TryParse(Port, out int portNum) || portNum < 1024 || portNum > 65535)
            {
                PortValidationMessage = "端口号必须是 1024 到 65535 之间的整数。";
                HasPortError = true;
                _errors[nameof(Port)] = new List<string> { PortValidationMessage };
            }

            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(nameof(Port)));
        }

        private void RefreshLanWarning()
        {
            LanWarningVisible = AllowLanAccess;
            if (!AllowLanAccess)
            {
                LanWarningText = string.Empty;
                return;
            }

            LanWarningText = string.IsNullOrWhiteSpace(AccessToken)
                ? "⚠ 危险：已允许局域网访问且【当前未设置令牌】，同网络任何设备均可无认证调用 Shortpad！"
                : "⚠ 开启后同网络设备可访问该端点，请妥善保管访问令牌并确认网络可信。";
        }

        private void RefreshClientConfigJson()
        {
            var localUrl = $"http://127.0.0.1:{Port}/mcp";
            var serverObj = new Dictionary<string, object>
            {
                ["url"] = localUrl
            };

            if (!string.IsNullOrWhiteSpace(AccessToken))
            {
                serverObj["headers"] = new Dictionary<string, string>
                {
                    ["Authorization"] = $"Bearer {AccessToken}"
                };
            }

            var root = new Dictionary<string, object>
            {
                ["mcpServers"] = new Dictionary<string, object>
                {
                    ["shortpad"] = serverObj
                }
            };

            ClientConfigJson = JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
        }

        private void SyncServerState()
        {
            IsRunning = _serverManager.IsRunning;
            LastError = _serverManager.LastError ?? string.Empty;

            switch (_serverManager.Status)
            {
                case McpServerStatus.Running:
                    StatusText = "运行中";
                    StatusBrush = new SolidColorBrush(Color.FromRgb(46, 139, 87));
                    break;
                case McpServerStatus.Starting:
                    StatusText = "启动中";
                    StatusBrush = new SolidColorBrush(Color.FromRgb(218, 165, 32));
                    break;
                case McpServerStatus.Error:
                    StatusText = "异常";
                    StatusBrush = new SolidColorBrush(Color.FromRgb(205, 92, 92));
                    break;
                default:
                    StatusText = "已停止";
                    StatusBrush = Brushes.Gray;
                    break;
            }

            CommandManager.InvalidateRequerySuggested();
        }

        public void AddCallLog(string actionName, string status, string detail)
        {
            Application.Current?.Dispatcher.Invoke(() =>
            {
                RecentCallLogs.Insert(0, new McpCallLogItem
                {
                    Timestamp = DateTime.Now.ToString("HH:mm:ss"),
                    ActionName = actionName,
                    Status = status,
                    Detail = detail
                });

                while (RecentCallLogs.Count > 100)
                {
                    RecentCallLogs.RemoveAt(RecentCallLogs.Count - 1);
                }
            });
        }

        private static void CopyToClipboard(string text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                Clipboard.SetText(text);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _serverManager.StopAsync();
        }

        #endregion

        #region INotifyPropertyChanged & INotifyDataErrorInfo

        public event PropertyChangedEventHandler? PropertyChanged;
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

        public bool HasErrors => _errors.Count > 0;

        public IEnumerable GetErrors(string? propertyName)
        {
            if (string.IsNullOrEmpty(propertyName)) return Enumerable.Empty<string>();
            return _errors.TryGetValue(propertyName, out var list) ? list : Enumerable.Empty<string>();
        }

        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #endregion
    }

    public class McpActionOption : INotifyPropertyChanged
    {
        public ActionType ActionType { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public bool IsDangerous { get; }

        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (_isChecked != value)
                {
                    _isChecked = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
                }
            }
        }

        public McpActionOption(ActionType actionType, string displayName, string description, bool isDangerous, bool isChecked)
        {
            ActionType = actionType;
            DisplayName = displayName;
            Description = description;
            IsDangerous = isDangerous;
            _isChecked = isChecked;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class McpCallLogItem
    {
        public string Timestamp { get; set; } = string.Empty;
        public string ActionName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
    }

    public class RelayCommand : ICommand
    {
        private readonly Action _execute;
        private readonly Func<bool>? _canExecute;

        public RelayCommand(Action execute, Func<bool>? canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
        public void Execute(object? parameter) => _execute();

        public event EventHandler? CanExecuteChanged
        {
            add => CommandManager.RequerySuggested += value;
            remove => CommandManager.RequerySuggested -= value;
        }
    }
}