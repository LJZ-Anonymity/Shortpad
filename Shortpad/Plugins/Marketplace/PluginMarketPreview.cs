using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using Shortpad.UI.Media;

namespace Shortpad.Plugins.Marketplace;

/// <summary>公共插件目录的轻量视图。安装仍在市场窗口中进行。</summary>
public sealed class PluginMarketPreview : UserControl
{
    private readonly StackPanel cards = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8),
        FontSize = 12, Opacity = .75 };
    private readonly Button refresh = CreateButton("刷新");
    private CancellationTokenSource? loading;

    public event EventHandler? CloseRequested;
    public event EventHandler? MarketRequested;
    internal event Action<MarketEntry>? AddRequested;

    private static Button CreateButton(string label, bool primary = false)
    {
        var button = new Button { Content = label, Width = double.NaN, Height = 28,
            Padding = new Thickness(10, 3, 10, 3) };
        button.SetResourceReference(StyleProperty, primary ? "BlueButton" : "BaseRoundedButton");
        return button;
    }

    public PluginMarketPreview()
    {
        var surface = new Border
        {
            Width = 330,
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1)
        };
        surface.SetResourceReference(Border.BackgroundProperty, "PopupSurfaceBrush");
        surface.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        surface.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
        Content = surface;

        var layout = new Grid();
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            layout.RowDefinitions.Add(new RowDefinition { Height = height });
        surface.Child = layout;
        void Place(UIElement element, int row)
        {
            Grid.SetRow(element, row);
            layout.Children.Add(element);
        }

        var heading = new DockPanel { LastChildFill = true };
        var close = CreateButton("×");
        close.Width = 28;
        close.Height = 28;
        close.Padding = new Thickness(0);
        close.FontSize = 16;
        close.VerticalAlignment = VerticalAlignment.Center;
        close.ToolTip = "关闭插件市场预览";
        close.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        surface.MouseLeftButtonDown += (_, e) =>
        {
            for (DependencyObject? node = e.OriginalSource as DependencyObject; node != null && node != surface;
                 node = node is ContentElement content ? ContentOperations.GetParent(content) ??
                     (content as FrameworkContentElement)?.Parent : VisualTreeHelper.GetParent(node))
            {
                if (node is ButtonBase or ScrollBar || node is Border { Tag: MarketEntry }) return;
            }
            if (e.ButtonState == MouseButtonState.Pressed)
                Window.GetWindow(this)?.DragMove();
        };
        var icon = new Rectangle { Width = 20, Height = 20, Margin = new Thickness(0, 0, 8, 0),
            OpacityMask = new ImageBrush(LucideIcons.Puzzle) };
        icon.SetResourceReference(Shape.FillProperty, "ImageBrush");
        title.Children.Add(icon);
        title.Children.Add(new TextBlock { Text = "插件市场", FontSize = 18, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center });
        heading.Children.Add(title);
        Place(heading, 0);

        var summary = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        refresh.Width = 48;
        refresh.Height = 28;
        refresh.Padding = new Thickness(0);
        refresh.VerticalAlignment = VerticalAlignment.Center;
        refresh.ToolTip = "刷新插件列表";
        DockPanel.SetDock(refresh, Dock.Right);
        summary.Children.Add(refresh);
        summary.Children.Add(new TextBlock { Text = "拖拽或右键添加动作", FontSize = 12, Opacity = .75,
            VerticalAlignment = VerticalAlignment.Center });
        Place(summary, 1);

        var body = new Grid();
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(status);
        var scroll = new ScrollViewer { Content = cards, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 1);
        body.Children.Add(scroll);
        Place(body, 2);

        var open = CreateButton("在官网浏览完整市场 ↗", primary: true);
        open.HorizontalAlignment = HorizontalAlignment.Stretch;
        open.Margin = new Thickness(0, 10, 0, 0);
        open.Click += (_, _) => MarketRequested?.Invoke(this, EventArgs.Empty);
        Place(open, 3);
        refresh.Click += async (_, _) => await LoadAsync();
    }

    internal void CancelLoading()
    {
        loading?.Cancel();
        loading = null;
    }

    internal async Task LoadAsync()
    {
        CancelLoading();
        using var request = new CancellationTokenSource();
        loading = request;
        cards.Children.Clear();
        status.Text = "正在加载插件索引…";
        refresh.IsEnabled = false;
        try
        {
            var entries = await MarketCatalog.LoadAsync(PluginMarketWindow.DefaultIndex, request.Token);
            var installed = await Task.Run(MarketInstaller.ReadInstalledVersions, request.Token);
            if (request.IsCancellationRequested) return;
            var plugins = entries.GroupBy(e => e.Plugin.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()).ToArray();
            int updates = plugins.Count(e => installed.TryGetValue(e.Plugin.Id, out var version) && version is not null &&
                MarketVersionStatus.Compare(e.Release.Version, version) is > 0);
            foreach (var entry in plugins)
            {
                var card = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 6), Tag = entry };
                card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                card.SetResourceReference(Border.BackgroundProperty, "WindowBackgroundBrush");
                var content = new StackPanel();
                content.Children.Add(new TextBlock { Text = entry.Plugin.Name, FontSize = 15, FontWeight = FontWeights.SemiBold });
                string update = installed.TryGetValue(entry.Plugin.Id, out var version) && version is not null &&
                    MarketVersionStatus.Compare(entry.Release.Version, version) is > 0 ? $" · 可从 {version} 更新" : "";
                content.Children.Add(new TextBlock { Text = $"{entry.Release.Version} · {entry.Plugin.Author}{update}",
                    FontSize = 12, Margin = new Thickness(0, 2, 0, 4), Opacity = .75 });
                content.Children.Add(new TextBlock { Text = entry.Plugin.Description, TextWrapping = TextWrapping.Wrap });
                card.Child = content;
                card.Cursor = Cursors.Hand;
                card.ToolTip = "拖到空白动作格，或右键添加。未安装的插件会自动安装。";
                var menu = new ContextMenu { Width = 240 };
                menu.SetResourceReference(StyleProperty, "CustomContextMenuStyle");
                menu.SetResourceReference(ForegroundProperty, "TextBrush");
                var add = new MenuItem { Header = "添加到通用面板空位", ToolTip = "使用当前通用面板的首个空位" };
                add.SetResourceReference(StyleProperty, "CustomMenuItemStyle");
                add.Click += (_, _) => AddRequested?.Invoke(entry);
                menu.Items.Add(add);
                card.ContextMenu = menu;
                Point? start = null;
                card.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(card);
                card.PreviewMouseLeftButtonUp += (_, _) => start = null;
                card.PreviewMouseMove += (_, e) =>
                {
                    if (start is not { } origin || e.LeftButton != MouseButtonState.Pressed) return;
                    var position = e.GetPosition(card);
                    if (Math.Abs(position.X - origin.X) < SystemParameters.MinimumHorizontalDragDistance &&
                        Math.Abs(position.Y - origin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                    start = null;
                    DragDrop.DoDragDrop(card, new DataObject(typeof(MarketEntry), entry), DragDropEffects.Copy);
                };
                cards.Children.Add(card);
            }
            status.Text = plugins.Length == 0 ? "暂无兼容的插件。" : $"发现 {plugins.Length} 个兼容插件，{updates} 个可更新";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested) status.Text = "加载失败，请刷新重试。\n" + ex.Message;
        }
        finally
        {
            if (ReferenceEquals(loading, request) || loading is null)
            {
                loading = null;
                refresh.IsEnabled = true;
            }
        }
    }
}
