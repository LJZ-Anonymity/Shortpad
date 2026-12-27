using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shortpad.Plugins.Marketplace;

/// <summary>A lightweight view of the public catalog. Installation remains in the market window.</summary>
public sealed class PluginMarketPreview : UserControl
{
    private readonly StackPanel cards = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private readonly Button refresh = new() { Content = "刷新", Padding = new Thickness(10, 4, 10, 4) };
    private CancellationTokenSource? loading;

    public event EventHandler? CloseRequested;
    public event EventHandler? MarketRequested;

    public PluginMarketPreview()
    {
        var surface = new Border
        {
            Width = 330,
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1)
        };
        surface.SetResourceReference(Border.BackgroundProperty, "PopupSurfaceBrush");
        surface.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        surface.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        Content = surface;

        var layout = new Grid();
        foreach (var height in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto })
            layout.RowDefinitions.Add(new RowDefinition { Height = height });
        surface.Child = layout;
        void Place(UIElement element, int row)
        {
            Grid.SetRow(element, row);
            layout.Children.Add(element);
        }

        var heading = new DockPanel { LastChildFill = true };
        var close = new Button { Content = "×", ToolTip = "关闭预览", Padding = new Thickness(8, 2, 8, 2) };
        close.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        DockPanel.SetDock(close, Dock.Right);
        heading.Children.Add(close);
        heading.Children.Add(new TextBlock { Text = "插件市场", FontSize = 19, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center });
        Place(heading, 0);

        var summary = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
        DockPanel.SetDock(refresh, Dock.Right);
        summary.Children.Add(refresh);
        summary.Children.Add(new TextBlock { Text = "公开索引 · 插件预览", VerticalAlignment = VerticalAlignment.Center });
        Place(summary, 1);

        var body = new StackPanel();
        body.Children.Add(status);
        body.Children.Add(new ScrollViewer { Content = cards, MaxHeight = 330,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Place(body, 2);

        var open = new Button { Content = "打开完整插件市场", Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(0, 10, 0, 0) };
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
            if (request.IsCancellationRequested) return;
            var plugins = entries.GroupBy(e => e.Plugin.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First()).ToArray();
            foreach (var entry in plugins)
            {
                var card = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 6) };
                card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
                var content = new StackPanel();
                content.Children.Add(new TextBlock { Text = entry.Plugin.Name, FontSize = 15, FontWeight = FontWeights.SemiBold });
                content.Children.Add(new TextBlock { Text = $"{entry.Release.Version} · {entry.Plugin.Author}",
                    FontSize = 12, Margin = new Thickness(0, 2, 0, 4), Opacity = .75 });
                content.Children.Add(new TextBlock { Text = entry.Plugin.Description, TextWrapping = TextWrapping.Wrap });
                card.Child = content;
                cards.Children.Add(card);
            }
            status.Text = plugins.Length == 0 ? "暂无兼容的插件。" : $"发现 {plugins.Length} 个兼容插件";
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
