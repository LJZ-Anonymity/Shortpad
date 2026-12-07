using Shortpad.Database.SettingRepositories;
using System.Runtime.CompilerServices;
using System.Collections.ObjectModel;
using System.Net.NetworkInformation;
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
using System.Net.Sockets;
using Shortpad.Managers;
using System.Text.Json;
using System.Net.Http;
using System.Windows;
using Shortpad.Mcp;
using System.Linq;
using System.Net;
using System;

namespace Shortpad.UserControls.SettingWindow.Auxiliary_Functions
{
    public class McpViewModel : INotifyPropertyChanged, INotifyDataErrorInfo, IAsyncDisposable
    {
        private static readonly HttpClient SharedHttpClient = new() { Timeout = TimeSpan.FromSeconds(3) };
        private static readonly Brush StartingBrush = CreateFrozenBrush(Color.FromRgb(218, 165, 32));
        private static readonly Brush RunningBrush = CreateFrozenBrush(Color.FromRgb(46, 139, 87));
        private static readonly Brush ErrorBrush = CreateFrozenBrush(Color.FromRgb(205, 92, 92));

        private static Brush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        private readonly Dictionary<string, List<string>> _errors = new();
        private readonly McpServerManager _serverManager;

        // 局域网 IP 缓存：仅在 AllowLanAccess 切换、手动刷新时重算
        private string _cachedLanIp = "127.0.0.1";
        private bool _hasUnsavedConfigChanges;

        public bool HasUnsavedConfigChanges => _hasUnsavedConfigChanges;

        public McpViewModel()
        {
            // 权限回调与日志回调全部转发到 McpRuntimeState（静态），不再依赖本 VM 实例
            var actionService = new McpActionService(
                isActionAllowed: McpRuntimeState.IsAllowed,
                onCallLogged: McpRuntimeState.AddLog);

            _serverManager = McpServerManager.Instance;
            _serverManager.ConfigureActionService(actionService);

            // 使用具名方法订阅，以便在 Dispose 时能正确退订，防止内存泄漏
            _serverManager.StatusChanged += ServerManager_StatusChanged;

            CopyEndpointCommand = new RelayCommand(() =>
            {
                RefreshLanIpIfNeeded();
                CopyToClipboard(EndpointUrl);
            });
            TestConnectionCommand = new RelayCommand(async () => await TestConnectionAsync(), () => IsRunning);
            DisableAllActionsCommand = new RelayCommand(DisableAllActions);
            CopyClientConfigCommand = new RelayCommand(() => CopyToClipboard(BuildClientConfigJson(includeRealToken: true)));
            GenerateTokenCommand = new RelayCommand(GenerateRandomToken);
            ResetAdvancedSettingsCommand = new RelayCommand(ResetAdvancedSettings);
            ClearCallLogsCommand = new RelayCommand(() => RecentCallLogs.Clear());

            LoadFromDatabase();
            _cachedLanIp = _allowLanAccess ? GetLanIPv4Address() : "127.0.0.1";

            ValidatePort();
            RefreshLanWarning();
            RefreshClientConfigJson();
            SyncServerState();

            // 若服务实际在运行（如 App 启动自动拉起），以运行时为准修正开关
            if (_serverManager.IsRunning && !_isEnabled)
            {
                _isEnabled = true;
                OnPropertyChanged(nameof(IsEnabled));
            }
        }

        private void ServerManager_StatusChanged(object? sender, EventArgs e)
        {
            Application.Current?.Dispatcher.BeginInvoke(SyncServerState);
        }

        // 供"关窗保存"使用：只落库，不启停服务
        public bool SaveConfigWithoutStarting()
        {
            ValidatePort();
            if (HasErrors) return false;

            try
            {
                var record = BuildSettingsRecord();
                McpSettingsRepository.SaveSettings(record);
                _hasUnsavedConfigChanges = false;
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"保存配置失败：{ex.Message}";
                return false;
            }
        }

        // 供 UI 绑定：权限状态已即时同步到运行时快照
        private void SyncPermissionsToRuntime()
        {
            var set = new HashSet<ActionType>();
            if (OpenFileEnabled) set.Add(ActionType.OpenFile);
            if (OpenWebsiteEnabled) set.Add(ActionType.OpenWebsite);
            if (OpenFilesEnabled) set.Add(ActionType.OpenFiles);
            if (OpenUwpAppEnabled) set.Add(ActionType.OpenUwpApp);
            if (OpenUriEnabled) set.Add(ActionType.OpenUri);
            McpRuntimeState.SetAllowed(set);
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
                _openFileEnabled = allowedSet.Contains(ActionType.OpenFile);
                _openWebsiteEnabled = allowedSet.Contains(ActionType.OpenWebsite);
                _openFilesEnabled = allowedSet.Contains(ActionType.OpenFiles);
                _openUwpAppEnabled = allowedSet.Contains(ActionType.OpenUwpApp);
                _openUriEnabled = allowedSet.Contains(ActionType.OpenUri);

                OnPropertyChanged(nameof(IsEnabled));
                OnPropertyChanged(nameof(Port));
                OnPropertyChanged(nameof(AllowLanAccess));
                OnPropertyChanged(nameof(AccessToken));
                OnPropertyChanged(nameof(RateLimitPerMinute));
                OnPropertyChanged(nameof(OpenFileEnabled));
                OnPropertyChanged(nameof(OpenWebsiteEnabled));
                OnPropertyChanged(nameof(OpenFilesEnabled));
                OnPropertyChanged(nameof(OpenUwpAppEnabled));
                OnPropertyChanged(nameof(OpenUriEnabled));

                // 数据库加载后把权限一次性写入运行时快照
                SyncPermissionsToRuntime();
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
            var allowedActionTypes = new HashSet<ActionType>();
            if (OpenFileEnabled) allowedActionTypes.Add(ActionType.OpenFile);
            if (OpenWebsiteEnabled) allowedActionTypes.Add(ActionType.OpenWebsite);
            if (OpenFilesEnabled) allowedActionTypes.Add(ActionType.OpenFiles);
            if (OpenUwpAppEnabled) allowedActionTypes.Add(ActionType.OpenUwpApp);
            if (OpenUriEnabled) allowedActionTypes.Add(ActionType.OpenUri);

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
        private bool _applyingEnabled;
        private bool _isBusy;
        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (SetProperty(ref _isBusy, value))
                {
                    OnPropertyChanged(nameof(IsNotBusy));
                }
            }
        }
        public bool IsNotBusy => !IsBusy;

        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                if (!SetProperty(ref _isEnabled, value)) return;
                if (_applyingEnabled) return;

                // 属性 setter 不能 await，fire-and-forget；失败在 ApplyEnabledAsync 内部回滚
                _ = ApplyEnabledAsync(value);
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
                    CommandManager.InvalidateRequerySuggested();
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
                    _hasUnsavedConfigChanges = true;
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

        public string EndpointUrl => $"http://{_cachedLanIp}:{Port}/mcp";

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

        private bool _openFileEnabled = true;
        public bool OpenFileEnabled
        {
            get => _openFileEnabled;
            set
            {
                if (SetProperty(ref _openFileEnabled, value))
                    OnPermissionChanged();
            }
        }

        private bool _openWebsiteEnabled = true;
        public bool OpenWebsiteEnabled
        {
            get => _openWebsiteEnabled;
            set
            {
                if (SetProperty(ref _openWebsiteEnabled, value))
                    OnPermissionChanged();
            }
        }

        private bool _openFilesEnabled;
        public bool OpenFilesEnabled
        {
            get => _openFilesEnabled;
            set
            {
                if (SetProperty(ref _openFilesEnabled, value))
                    OnPermissionChanged();
            }
        }

        private bool _openUwpAppEnabled = true;
        public bool OpenUwpAppEnabled
        {
            get => _openUwpAppEnabled;
            set
            {
                if (SetProperty(ref _openUwpAppEnabled, value))
                    OnPermissionChanged();
            }
        }

        private bool _openUriEnabled;
        public bool OpenUriEnabled
        {
            get => _openUriEnabled;
            set
            {
                if (SetProperty(ref _openUriEnabled, value))
                    OnPermissionChanged();
            }
        }

        // 权限变更统一入口：先同步到运行时快照（立即生效），再持久化到数据库
        private void OnPermissionChanged()
        {
            SyncPermissionsToRuntime();
            PersistPermissionsToDatabase();
        }

        // 只更新 AllowedActionTypes 一列，不碰端口 / 令牌 / 局域网 / 速率等
        private void PersistPermissionsToDatabase()
        {
            try
            {
                var record = McpSettingsRepository.GetSettings();

                var set = new HashSet<ActionType>();
                if (OpenFileEnabled) set.Add(ActionType.OpenFile);
                if (OpenWebsiteEnabled) set.Add(ActionType.OpenWebsite);
                if (OpenFilesEnabled) set.Add(ActionType.OpenFiles);
                if (OpenUwpAppEnabled) set.Add(ActionType.OpenUwpApp);
                if (OpenUriEnabled) set.Add(ActionType.OpenUri);

                record.AllowedActionTypes = set;
                McpSettingsRepository.SaveSettings(record);
            }
            catch (Exception ex)
            {
                // 运行时快照已生效，写库失败不影响本次会话，但重启后会回到旧值
                LastError = $"保存动作权限失败：{ex.Message}";
                AddCallLog("system.permission", "保存失败", ex.Message);
            }
        }

        public ObservableCollection<McpCallLogItem> RecentCallLogs => McpRuntimeState.RecentCallLogs;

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
                    _cachedLanIp = value ? GetLanIPv4Address() : "127.0.0.1";
                    _hasUnsavedConfigChanges = true;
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
                    _hasUnsavedConfigChanges = true;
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
                    RefreshClientConfigJson();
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
                if (SetProperty(ref _rateLimitPerMinute, normalized))
                {
                    _hasUnsavedConfigChanges = true;
                }
            }
        }

        private string _clientConfigJson = string.Empty;
        public string ClientConfigJson
        {
            get => _clientConfigJson;
            private set => SetProperty(ref _clientConfigJson, value);
        }

        public string ClientConfigCopyToolTip =>
            !string.IsNullOrWhiteSpace(AccessToken) && !IsTokenPlainText
                ? "点击复制配置（剪贴板内容将包含真实访问令牌）"
                : "点击复制配置";

        public string ClientConfigLanHint
        {
            get
            {
                if (!AllowLanAccess) return string.Empty;
                if (_cachedLanIp == "127.0.0.1")
                    return "未检测到可用的局域网地址，请检查网络连接";
                return $"若需在局域网其他设备使用此配置，请把 url 中的 127.0.0.1 改为 {_cachedLanIp}";
            }
        }

        public bool ClientConfigLanHintVisible => AllowLanAccess;

        #endregion

        #region 命令定义
        public ICommand CopyEndpointCommand { get; }
        public ICommand TestConnectionCommand { get; }
        public ICommand DisableAllActionsCommand { get; }
        public ICommand CopyClientConfigCommand { get; }
        public ICommand GenerateTokenCommand { get; }
        public ICommand ResetAdvancedSettingsCommand { get; }
        public ICommand ClearCallLogsCommand { get; }

        private async Task ApplyEnabledAsync(bool enable)
        {
            _applyingEnabled = true;
            IsBusy = true;
            try
            {
                if (!enable)
                {
                    await _serverManager.StopAsync();
                    PersistIsEnabled(false);
                    _hasUnsavedConfigChanges = false;
                    SyncServerState();
                    AddCallLog("system.stop", "成功", "服务已停止");
                    return;
                }

                // 开启前校验
                ValidatePort();
                if (HasErrors)
                {
                    RollbackEnabled();
                    return;
                }

                var record = BuildSettingsRecord();

                // 局域网 + 无令牌：每次启动都警告一次（开关打开即启动，语义正确）
                if (record.AllowLanAccess && string.IsNullOrWhiteSpace(record.AccessToken))
                {
                    var res = MessageBox.Show(
                        "已开启「允许局域网访问」但未设置访问令牌，同网络设备可无认证调用 Shortpad。\n\n是否仍要启用？",
                        "局域网无令牌安全警告",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (res != MessageBoxResult.Yes)
                    {
                        RollbackEnabled();
                        return;
                    }
                }

                var options = new McpServerOptions(
                    Port: record.Port,
                    AllowLanAccess: record.AllowLanAccess,
                    AccessToken: record.AccessToken,
                    RateLimitPerMinute: record.RateLimitPerMinute);

                try
                {
                    await _serverManager.StopAsync();
                    await _serverManager.StartAsync(options);
                }
                catch (Exception ex)
                {
                    SyncServerState();
                    LastError = ex.Message;
                    AddCallLog("system.start", "失败", ex.Message);
                    MessageBox.Show($"MCP 服务启动失败：\n{ex.Message}", "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
                    RollbackEnabled();
                    return;
                }

                // 启动成功 = 把界面全部值落库，清除脏标志
                McpSettingsRepository.SaveSettings(record);
                _hasUnsavedConfigChanges = false;

                SyncServerState();
                AddCallLog("system.start", "成功", $"服务已在 {EndpointUrl} 启动");
            }
            finally
            {
                _applyingEnabled = false;
                IsBusy = false;
            }
        }

        // 启动失败/取消：开关回滚为 false，不触发新的 ApplyEnabledAsync
        private void RollbackEnabled()
        {
            if (!_isEnabled) return;
            _applyingEnabled = true;
            _isEnabled = false;
            OnPropertyChanged(nameof(IsEnabled));
            _applyingEnabled = false;
        }

        // 只写 IsEnabled 一列，避免把界面上其它字段顺带落库
        private void PersistIsEnabled(bool value)
        {
            try
            {
                var record = McpSettingsRepository.GetSettings();
                record.IsEnabled = value;
                McpSettingsRepository.SaveSettings(record);
            }
            catch (Exception ex)
            {
                LastError = $"保存启用状态失败：{ex.Message}";
            }
        }

        private async Task TestConnectionAsync()
        {
            if (!_serverManager.IsRunning)
            {
                MessageBox.Show("MCP 服务当前未启动，请先启用服务。", "测试连接", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            RefreshLanIpIfNeeded();

            if (!int.TryParse(Port, out int portNum) || portNum < 1024 || portNum > 65535)
            {
                MessageBox.Show("端口号无效，无法测试连接。", "测试连接", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var probeUrl = $"http://127.0.0.1:{portNum}/mcp";

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, probeUrl);
                if (!string.IsNullOrWhiteSpace(AccessToken))
                {
                    req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", AccessToken.Trim());
                }

                using var resp = await SharedHttpClient.SendAsync(req);
                var statusCode = (int)resp.StatusCode;

                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                {
                    MessageBox.Show(
                        "端点可达，但访问令牌不正确。\n请确认「访问令牌」与请求头中的 Bearer 一致。",
                        "测试连接",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    AddCallLog("system.ping", "令牌无效", $"HTTP {statusCode}");
                    return;
                }

                if (resp.IsSuccessStatusCode)
                {
                    var suffix = AllowLanAccess ? "（仅验证本机监听；局域网可访问性请用其他设备确认）" : string.Empty;
                    new ToastManager().Show($"端点可达（HTTP {statusCode}）{suffix}", ToastType.Success);
                    AddCallLog("system.ping", "成功", $"HTTP {statusCode}");
                    return;
                }

                if (statusCode is >= 400 and < 500)
                {
                    var note = resp.StatusCode == HttpStatusCode.MethodNotAllowed
                        ? "端点可达（不支持 GET 探测，但服务在运行）"
                        : $"端点有响应（HTTP {statusCode}）";
                    var suffix = AllowLanAccess ? "（仅验证本机监听）" : string.Empty;
                    MessageBox.Show($"{note}{suffix}", "测试连接", MessageBoxButton.OK, MessageBoxImage.Information);
                    AddCallLog("system.ping", "成功", $"HTTP {statusCode}");
                    return;
                }

                MessageBox.Show($"端点有响应但状态异常（HTTP {statusCode}）", "测试连接", MessageBoxButton.OK, MessageBoxImage.Warning);
                AddCallLog("system.ping", "异常状态", $"HTTP {statusCode}");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"连接失败：{ex.Message}\n地址：{probeUrl}", "测试连接", MessageBoxButton.OK, MessageBoxImage.Warning);
                AddCallLog("system.ping", "失败", ex.Message);
            }
        }

        private void DisableAllActions()
        {
            _openFileEnabled = false;
            _openWebsiteEnabled = false;
            _openFilesEnabled = false;
            _openUwpAppEnabled = false;
            _openUriEnabled = false;

            OnPropertyChanged(nameof(OpenFileEnabled));
            OnPropertyChanged(nameof(OpenWebsiteEnabled));
            OnPropertyChanged(nameof(OpenFilesEnabled));
            OnPropertyChanged(nameof(OpenUwpAppEnabled));
            OnPropertyChanged(nameof(OpenUriEnabled));

            OnPermissionChanged();
        }

        private void GenerateRandomToken()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(24);
            AccessToken = "sp_" + Convert.ToHexString(bytes).ToLowerInvariant();
            IsTokenPlainText = true;
        }

        private void ResetAdvancedSettings()
        {
            var result = MessageBox.Show(
                "确定要恢复默认设置吗？\n\n" +
                "端口、局域网访问、访问令牌和速率限制都会被重置为默认值。\n" +
                "注意：仅重置界面上的值，需要重新启动服务或关闭窗口保存后才会生效。",
                "恢复默认设置",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes) return;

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

        private void RefreshLanIpIfNeeded()
        {
            if (!AllowLanAccess) return;
            var newIp = GetLanIPv4Address();
            if (newIp == _cachedLanIp) return;

            _cachedLanIp = newIp;
            OnPropertyChanged(nameof(EndpointUrl));
            RefreshClientConfigJson();
        }

        private void RefreshClientConfigJson()
        {
            ClientConfigJson = BuildClientConfigJson(includeRealToken: IsTokenPlainText);
            OnPropertyChanged(nameof(ClientConfigCopyToolTip));
            OnPropertyChanged(nameof(ClientConfigLanHint));
            OnPropertyChanged(nameof(ClientConfigLanHintVisible));
        }

        private string BuildClientConfigJson(bool includeRealToken)
        {
            var localUrl = $"http://127.0.0.1:{Port}/mcp";
            var serverObj = new Dictionary<string, object>
            {
                ["url"] = localUrl
            };

            if (!string.IsNullOrWhiteSpace(AccessToken))
            {
                var tokenDisplay = includeRealToken ? AccessToken : "<YOUR_TOKEN>";
                serverObj["headers"] = new Dictionary<string, string>
                {
                    ["Authorization"] = $"Bearer {tokenDisplay}"
                };
            }

            var root = new Dictionary<string, object>
            {
                ["mcpServers"] = new Dictionary<string, object>
                {
                    ["shortpad"] = serverObj
                }
            };

            return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
        }

        private void SyncServerState()
        {
            IsRunning = _serverManager.IsRunning;
            LastError = _serverManager.LastError ?? string.Empty;

            switch (_serverManager.Status)
            {
                case McpServerStatus.Running:
                    StatusText = "运行中";
                    StatusBrush = RunningBrush;
                    break;
                case McpServerStatus.Starting:
                    StatusText = "启动中";
                    StatusBrush = StartingBrush;
                    break;
                case McpServerStatus.Error:
                    StatusText = "异常";
                    StatusBrush = ErrorBrush;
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
            McpRuntimeState.AddLog(actionName, status, detail);
        }

        private static void CopyToClipboard(string text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                Clipboard.SetText(text);
                new ToastManager().Show("已复制到剪贴板", ToastType.Success);
            }
        }

        private static string GetLanIPv4Address()
        {
            try
            {
                var candidates = new List<(NetworkInterface Ni, IPAddress Addr)>();
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                    foreach (var addr in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (addr.Address.AddressFamily == AddressFamily.InterNetwork
                            && !IPAddress.IsLoopback(addr.Address))
                        {
                            candidates.Add((ni, addr.Address));
                        }
                    }
                }

                foreach (var (ni, addr) in candidates)
                {
                    var gateways = ni.GetIPProperties().GatewayAddresses;
                    if (gateways.Any(g => g.Address != null
                                          && !g.Address.Equals(IPAddress.Any)
                                          && !g.Address.Equals(IPAddress.IPv6Any)))
                    {
                        return addr.ToString();
                    }
                }

                return candidates.Count > 0 ? candidates[0].Addr.ToString() : "127.0.0.1";
            }
            catch
            {
                return "127.0.0.1";
            }
        }

        public ValueTask DisposeAsync()
        {
            _serverManager.StatusChanged -= ServerManager_StatusChanged;
            return ValueTask.CompletedTask;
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

    internal static class McpRuntimeState
    {
        private static readonly object PermissionLock = new();
        private static HashSet<ActionType> _allowed = new();

        public static ObservableCollection<McpCallLogItem> RecentCallLogs { get; } = new();

        public static void SetAllowed(IEnumerable<ActionType> allowed)
        {
            lock (PermissionLock)
            {
                _allowed = new HashSet<ActionType>(allowed);
            }
        }

        public static bool IsAllowed(ActionType actionType)
        {
            lock (PermissionLock)
            {
                return _allowed.Contains(actionType);
            }
        }

        public static void AddLog(string actionName, string status, string detail)
        {
            var item = new McpCallLogItem
            {
                Timestamp = DateTime.Now.ToString("HH:mm:ss"),
                ActionName = actionName,
                Status = status,
                Detail = detail
            };

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null) return;

            if (dispatcher.CheckAccess())
                InsertLog(item);
            else
                dispatcher.BeginInvoke(() => InsertLog(item));
        }

        private static void InsertLog(McpCallLogItem item)
        {
            RecentCallLogs.Insert(0, item);
            while (RecentCallLogs.Count > 100)
            {
                RecentCallLogs.RemoveAt(RecentCallLogs.Count - 1);
            }
        }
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