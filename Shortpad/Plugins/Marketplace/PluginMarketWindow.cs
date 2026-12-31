using System.Windows;
using System.Windows.Controls;
using System.IO;
using Microsoft.Win32;
using Shortpad.Helpers.Platform;

namespace Shortpad.Plugins.Marketplace;

internal sealed class PluginMarketWindow : Window
{
    internal const string DefaultIndex =
        "https://api.github.com/repos/LJZ-Anonymity/Shortpad.PluginRegistry/contents/index.json?ref=main";
    private readonly TextBox source = new() { MinWidth = 260 };
    private readonly TextBox search = new() { Margin = new Thickness(0, 8, 0, 8) };
    private readonly ListBox list = new() { DisplayMemberPath = nameof(MarketRow.Label), MinHeight = 140 };
    private readonly TextBlock details = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button refresh = new() { Content = "加载索引" };
    private readonly Button browse = new() { Content = "选择文件", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button install = new() { Content = "安装所选版本", IsEnabled = false };
    private readonly Button restore = new() { Content = "恢复上一备份", IsEnabled = false, Margin = new Thickness(8, 0, 0, 0) };
    private MarketEntry[] entries = [];
    private Dictionary<string, string?> installed = new(StringComparer.OrdinalIgnoreCase);
    private sealed record MarketRow(MarketEntry Entry, string? InstalledVersion, bool IsInstalled)
    {
        internal int? Comparison => InstalledVersion is null ? null : MarketVersionStatus.Compare(Entry.Release.Version, InstalledVersion);
        public string Label => $"{Entry.Plugin.Name}  {Entry.Release.Version} · {State}";
        internal string State => !IsInstalled ? "未安装" : Comparison switch
        {
            > 0 => $"可更新（已安装 {InstalledVersion}）",
            0 => "已安装此版本",
            < 0 => $"已安装较新版本 {InstalledVersion}",
            _ => "已安装，版本待确认"
        };
    }
    internal bool Changed { get; private set; }

    internal PluginMarketWindow()
    {
        Title = "插件市场";
        Width = 650;
        Height = 520;
        MinWidth = 440;
        MinHeight = 360;
        SetResourceReference(BackgroundProperty, "PopupSurfaceBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        var grid = new Grid { Margin = new Thickness(16) };
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto,
                     new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            grid.RowDefinitions.Add(new RowDefinition { Height = height });
        Content = grid;
        void Place(UIElement element, int row) { Grid.SetRow(element, row); grid.Children.Add(element); }
        Place(new TextBlock { Text = "可信 GitHub 索引地址或本地 JSON 文件" }, 0);
        var sourceRow = new DockPanel { Margin = new Thickness(0, 4, 0, 0), LastChildFill = true };
        DockPanel.SetDock(refresh, Dock.Right);
        DockPanel.SetDock(browse, Dock.Right);
        sourceRow.Children.Add(refresh);
        sourceRow.Children.Add(browse);
        sourceRow.Children.Add(source);
        Place(sourceRow, 1);
        search.ToolTip = "搜索插件名称、ID 或作者";
        Place(search, 2);
        Place(list, 3);
        Place(details, 4);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(install);
        actions.Children.Add(restore);
        Place(actions, 5);
        status.Margin = new Thickness(0, 8, 0, 0);
        Place(status, 6);
        status.Text = "请先确认索引来源可信。插件以当前用户权限运行。";
        source.Text = DefaultIndex;
        try
        {
            if (File.Exists(SourceFile) && File.ReadAllText(SourceFile).Trim() is { Length: > 0 } saved)
                source.Text = saved;
        }
        catch (IOException) { }
        search.TextChanged += (_, _) => Filter();
        source.TextChanged += (_, _) =>
        {
            entries = [];
            Filter();
        };
        list.SelectionChanged += (_, _) => ShowSelection();
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog { Filter = "JSON 索引 (*.json)|*.json" };
            if (dialog.ShowDialog(this) == true) source.Text = dialog.FileName;
        };
        refresh.Click += async (_, _) => await RunAsync(async () =>
        {
            entries = [];
            Filter();
            entries = await MarketCatalog.LoadAsync(source.Text.Trim(), CancellationToken.None);
            installed = await Task.Run(MarketInstaller.ReadInstalledVersions);
            Directory.CreateDirectory(Path.GetDirectoryName(SourceFile)!);
            File.WriteAllText(SourceFile, source.Text.Trim());
            Filter();
            int updates = entries.GroupBy(e => e.Plugin.Id, StringComparer.OrdinalIgnoreCase)
                .Count(g => installed.TryGetValue(g.Key, out var version) && version is not null &&
                    g.Any(e => MarketVersionStatus.Compare(e.Release.Version, version) is > 0));
            status.Text = $"已加载 {entries.Length} 个兼容版本，{updates} 个插件有更新。";
        });
        install.Click += async (_, _) =>
        {
            if (list.SelectedItem is not MarketRow row) return;
            var entry = row.Entry;
            string operation = row.Comparison is > 0 ? "更新" : "安装";
            if (MessageBox.Show(this, $"{operation} {entry.Plugin.Name} {entry.Release.Version}？\n" +
                (row.IsInstalled ? row.State + "\n" : "") +
                $"作者：{entry.Plugin.Author}\n仓库：{entry.Plugin.Repository}\nSHA-256：{entry.Release.Sha256}\n" +
                "安装前通过 GitHub CLI 验证发布证明。插件以当前用户权限运行，请确认信任索引和作者。",
                "确认安装", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunAsync(async () =>
            {
                await MarketInstaller.InstallAsync(entry, CancellationToken.None);
                Changed = true;
                installed = await Task.Run(MarketInstaller.ReadInstalledVersions);
                Filter(entry);
                status.Text = operation + "完成。";
            });
        };
        restore.Click += async (_, _) =>
        {
            if (list.SelectedItem is not MarketRow row ||
                MessageBox.Show(this, "恢复此插件最近一次备份？当前版本将被替换。", "确认恢复",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await RunAsync(async () =>
            {
                await MarketInstaller.RestorePreviousAsync(row.Entry.Plugin.Id, entries, CancellationToken.None);
                Changed = true;
                installed = await Task.Run(MarketInstaller.ReadInstalledVersions);
                Filter(row.Entry);
                status.Text = "备份已恢复。";
            });
        };
        Closing += (_, e) => { if (!IsEnabled) e.Cancel = true; };
        Loaded += (_, _) => refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static string SourceFile => Path.Combine(AppPathHelper.AppDataRoot, "PluginSettings", "market-source.txt");

    private void Filter(MarketEntry? selected = null)
    {
        selected ??= (list.SelectedItem as MarketRow)?.Entry;
        string query = search.Text.Trim();
        list.ItemsSource = entries.Where(e => e.Plugin.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            e.Plugin.Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            e.Plugin.Author.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(e => new MarketRow(e, installed.GetValueOrDefault(e.Plugin.Id), installed.ContainsKey(e.Plugin.Id))).ToArray();
        if (selected is not null)
            list.SelectedItem = list.Items.Cast<MarketRow>().FirstOrDefault(r => r.Entry == selected);
        ShowSelection();
    }

    private void ShowSelection()
    {
        var row = list.SelectedItem as MarketRow;
        var entry = row?.Entry;
        install.IsEnabled = entry is not null;
        install.Content = row?.Comparison is > 0 ? "更新所选插件" : "安装所选版本";
        restore.IsEnabled = entry is not null && MarketInstaller.HasBackup(entry.Plugin.Id);
        details.Text = entry is null ? "" :
            $"{row!.State}\n{entry.Plugin.Description}\n{entry.Plugin.Id} · {entry.Plugin.License}\n{entry.Plugin.Repository}";
    }

    private async Task RunAsync(Func<Task> operation)
    {
        IsEnabled = false;
        status.Text = "处理中…";
        try { await operation(); }
        catch (Exception ex) { status.Text = "操作失败：" + ex.Message; }
        finally { IsEnabled = true; ShowSelection(); }
    }
}
