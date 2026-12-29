using System.IO;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shortpad.Contracts.Hosting;
using Shortpad.Contracts.Plugins;
using Shortpad.Helpers.Platform;
using Shortpad.Managers;
using Shortpad.Plugins;
using Shortpad.Windows.ToolWindows;

namespace Shortpad.Views.Settings.Integration.Plugins;

public partial class PluginManagementControl : UserControl
{
    private sealed class PluginRow(string path, string name, bool enabled, bool running, ModuleMetadata? metadata) : INotifyPropertyChanged
    {
        public string Path => path;
        public string Name => name;
        public bool Enabled => enabled;
        public ModuleMetadata? Metadata => metadata;
        public bool Running { get; private set; } = running;
        public string Status => !Enabled ? "已禁用" : Running ? "宿主已连接" : "按需加载";
        public event PropertyChangedEventHandler? PropertyChanged;
        public void SetRunning(bool value)
        {
            if (Running == value) return;
            Running = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
        }
    }

    private ModuleLoader.PluginSettingsSession? _settingsSession;
    private readonly Dictionary<string, Control> _settingsEditors = new(StringComparer.Ordinal);
    private bool _busy;
    private bool _loaded;
    private bool _inspecting;
    private readonly HashSet<string> _attempted = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DateTime Timestamp, ModuleMetadata Metadata)> _details = new(StringComparer.OrdinalIgnoreCase);
    private PluginRow? Selected => PluginList.SelectedItem as PluginRow;
    private ModuleLoader Loader => ActionManager.SharedModuleLoader;

    public PluginManagementControl()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            if (_loaded) return;
            _loaded = true;
            Loader.PluginStateChanged += OnPluginStateChanged;
            Refresh();
            _ = InspectSelectedAsync();
        };
        Unloaded += (_, _) =>
        {
            _loaded = false;
            CloseSettings();
            Loader.PluginStateChanged -= OnPluginStateChanged;
        };
    }

    private void OnPluginStateChanged()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (_loaded) RefreshHostStates();
        }));
    }

    private void RefreshHostStates()
    {
        var active = Loader.GetAllCachedMetadata().Select(x => x.ModulePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in PluginList.Items.OfType<PluginRow>())
            row.SetRunning(active.Contains(row.Path));
        ShowDetails();
    }

    private void Refresh(string? selectPath = null)
    {
        selectPath ??= Selected?.Path;
        try
        {
            var active = Loader.GetAllCachedMetadata()
                .GroupBy(x => x.ModulePath, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Metadata, StringComparer.OrdinalIgnoreCase);
            string root = AppPathHelper.PluginFolder;
            var rows = (Directory.Exists(root) ? Directory.EnumerateFiles(root, "*.dll") : [])
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .Select(p =>
                {
                    bool running = active.TryGetValue(p, out var meta);
                    if (!running && _details.TryGetValue(p, out var cached) && cached.Timestamp == File.GetLastWriteTimeUtc(p))
                        meta = cached.Metadata;
                    return new PluginRow(p, meta?.Name ?? Path.GetFileNameWithoutExtension(p),
                        PluginAvailabilityStore.Current.IsEnabled(p), running, meta);
                }).ToList();
            PluginList.ItemsSource = rows;
            Summary.Text = $"本地插件 · {rows.Count} 个";
            PluginList.SelectedItem = rows.FirstOrDefault(r => string.Equals(r.Path, selectPath, StringComparison.OrdinalIgnoreCase))
                ?? rows.FirstOrDefault();
            ShowDetails();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        {
            Feedback.Text = "读取插件列表失败：" + ex.Message;
        }
    }

    private void ShowDetails()
    {
        if (_settingsSession is not null) return;
        var row = Selected;
        Details.Visibility = row is null ? Visibility.Collapsed : Visibility.Visible;
        if (row is null) return;
        PluginName.Text = row.Name;
        PluginInfo.Text = row.Metadata is { } m ? $"版本 {m.Version} · {m.Author}" : "读取信息可查看版本、作者和描述";
        PluginDescription.Text = row.Metadata?.Description ?? "";
        PluginPath.Text = row.Path;
        EnabledCheck.IsChecked = row.Enabled;
        // 已连接的宿主也支持再次 activate；后台任务完成与宿主退出是不同事件。
        SettingsButton.Visibility = row.Metadata?.HasSettings == true && row.Enabled ? Visibility.Visible : Visibility.Collapsed;
        SettingsButton.IsEnabled = !_busy;
        StartButton.IsEnabled = !_busy && row.Enabled;
        StopButton.IsEnabled = !_busy && row.Running;
    }

    private void PluginList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ShowDetails();
        _ = InspectSelectedAsync();
    }
    private void Refresh_Click(object sender, RoutedEventArgs e) { if (!_busy) { Feedback.Text = ""; Refresh(); } }

    private async Task RunAsync(Action operation, string? selectPath, string success)
    {
        if (_busy) return;
        _busy = true;
        IsEnabled = false;
        try
        {
            await Task.Run(operation);
            Feedback.Text = success;
        }
        catch (Exception ex) { Feedback.Text = "操作失败：" + ex.Message; }
        finally
        {
            _busy = false;
            IsEnabled = true;
            Refresh(selectPath);
        }
    }

    private void Market_Click(object sender, RoutedEventArgs e)
    {
        var window = new Shortpad.Plugins.Marketplace.PluginMarketWindow { Owner = Window.GetWindow(this) };
        window.ShowDialog();
        if (window.Changed) Refresh();
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            string? source = PluginFileDialog.Select(Window.GetWindow(this));
            if (source is null) return;
            string destination = PluginPackageFiles.DestinationFor(source);
            if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            { Refresh(destination); return; }
            bool overwrite = File.Exists(destination);
            if (overwrite && ThemeConfirmWindow.Show("同名插件已存在。替换会停止该插件。是否继续？",
                "更新插件", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunAsync(() => PluginPackageFiles.Install(source, overwrite), destination, "插件文件已安装。");
        }
        catch (Exception ex) { Feedback.Text = "无法选择插件：" + ex.Message; }
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppPathHelper.PluginFolder);
            Process.Start(new ProcessStartInfo(AppPathHelper.PluginFolder) { UseShellExecute = true });
        }
        catch (Exception ex) { Feedback.Text = "无法打开目录：" + ex.Message; }
    }

    private async void Enabled_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        bool enabled = EnabledCheck.IsChecked == true;
        await RunAsync(() =>
        {
            PluginAvailabilityStore.Current.SetEnabled(row.Path, enabled);
            if (!enabled) Loader.UnloadPluginFile(row.Path);
        }, row.Path, enabled ? "已允许使用。" : "已禁用。");
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        if (ThemeConfirmWindow.Show("启动会执行此插件的本地代码。是否继续？", "启动插件",
            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await RunAsync(() => Loader.LoadModule(row.Path), row.Path, "启动请求已处理，请查看运行状态。");
    }

    private async Task InspectSelectedAsync()
    {
        if (!_loaded || _busy || _inspecting || Selected is not { Enabled: true, Metadata: null } row ||
            !_attempted.Add(row.Path)) return;
        _inspecting = true;
        try
        {
            var timestamp = File.GetLastWriteTimeUtc(row.Path);
            var metadata = await Task.Run(() => Loader.InspectPluginFile(row.Path));
            _details[row.Path] = (timestamp, metadata);
        }
        catch (Exception ex) { if (_loaded) Feedback.Text = "读取插件信息失败：" + ex.Message; }
        finally
        {
            _inspecting = false;
            if (_loaded && !_busy) Refresh();
        }
    }

    private async void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || Selected is not { Enabled: true } row || row.Metadata?.HasSettings != true) return;
        _busy = true;
        IsEnabled = false;
        try
        {
            var session = await Task.Run(() => ModuleLoader.PluginSettingsSession.Open(Loader, row.Path));
            if (!_loaded || Selected?.Path != row.Path)
            {
                await Task.Run(session.Dispose);
                return;
            }
            _settingsSession = session;
            SettingsHeading.Text = session.Page.Title;
            SettingsFields.Children.Clear();
            _settingsEditors.Clear();
            foreach (var field in session.Page.Fields)
            {
                SettingsFields.Children.Add(new TextBlock { Text = field.Label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,4) });
                if (!string.IsNullOrWhiteSpace(field.Description))
                    SettingsFields.Children.Add(new TextBlock { Text = field.Description, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,4) });
                Control editor = field.Kind switch
                {
                    PluginSettingKind.Boolean => new CheckBox(),
                    PluginSettingKind.Choice => new ComboBox { ItemsSource = field.Choices },
                    _ => new TextBox { MaxLength = 1024 }
                };
                _settingsEditors.Add(field.Id, editor);
                SetValue(editor, field.Value);
                SettingsFields.Children.Add(editor);
            }
            Feedback.Text = "";
            ManagementCard.Visibility = Details.Visibility = Visibility.Collapsed;
            PluginSettingsCard.Visibility = Visibility.Visible;
        }
        catch (Exception ex) { CloseSettings(); Feedback.Text = "读取插件设置失败：" + ex.Message; }
        finally { _busy = false; IsEnabled = true; if (_loaded && _settingsSession is null) ShowDetails(); }
    }

    private static void SetValue(Control control, string value)
    {
        if (control is CheckBox check) check.IsChecked = value == "true";
        else if (control is ComboBox choice) choice.SelectedItem = value;
        else if (control is TextBox input) input.Text = value;
    }

    private void SettingsDefaults_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsSession is null || _busy) return;
        foreach (var field in _settingsSession.Page.Fields)
            SetValue(_settingsEditors[field.Id], field.DefaultValue);
    }

    private async void SettingsSave_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsSession is not { } session || _busy) return;
        _busy = true;
        IsEnabled = false;
        try
        {
            var values = _settingsEditors.ToDictionary(k => k.Key, k => k.Value switch
            {
                CheckBox check => check.IsChecked == true ? "true" : "false",
                ComboBox choice => choice.SelectedItem as string ?? "",
                TextBox input => input.Text,
                _ => ""
            }, StringComparer.Ordinal);
            PluginSettingsValidation.ValidateValues(session.Page, values);
            await Task.Run(() => session.Save(values));
            if (_loaded && ReferenceEquals(_settingsSession, session)) Feedback.Text = "插件设置已保存。";
        }
        catch (Exception ex) { if (_loaded) Feedback.Text = "保存插件设置失败：" + ex.Message; }
        finally { _busy = false; IsEnabled = true; if (_loaded && _settingsSession is null) ShowDetails(); }
    }

    private void SettingsBack_Click(object sender, RoutedEventArgs e) { if (!_busy) CloseSettings(); }

    private void CloseSettings()
    {
        var session = _settingsSession;
        _settingsSession = null;
        if (session is not null) _ = Task.Run(session.Dispose);
        _settingsEditors.Clear();
        SettingsFields.Children.Clear();
        PluginSettingsCard.Visibility = Visibility.Collapsed;
        ManagementCard.Visibility = Visibility.Visible;
        ShowDetails();
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        await RunAsync(() => Loader.UnloadPluginFile(row.Path), row.Path, "已停止插件。");
    }

    private async void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } row) return;
        if (ThemeConfirmWindow.Show("卸载将删除此 DLL 并停止插件。已有动作可能需要重新配置，插件数据会保留。是否继续？",
            "卸载插件", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        await RunAsync(() => PluginPackageFiles.Uninstall(row.Path), null, "插件已卸载，数据已保留。");
    }
}
