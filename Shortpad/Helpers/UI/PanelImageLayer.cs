using System.Windows.Media;
using System.Windows;

namespace Shortpad.Helpers.UI;

// A non-interactive layer above the existing color and below the button content.
public sealed class PanelImageLayer : FrameworkElement
{
    public static readonly DependencyProperty TableProperty = DependencyProperty.Register(
        nameof(Table), typeof(string), typeof(PanelImageLayer), new FrameworkPropertyMetadata(null, MappingChanged));
    public static readonly DependencyProperty IdProperty = DependencyProperty.Register(
        nameof(Id), typeof(int), typeof(PanelImageLayer), new FrameworkPropertyMetadata(-1, MappingChanged));
    public static readonly DependencyProperty WholePageProperty = DependencyProperty.Register(
        nameof(WholePage), typeof(bool), typeof(PanelImageLayer), new FrameworkPropertyMetadata(false, MappingChanged));
    public static readonly DependencyProperty TitleBarProperty = DependencyProperty.Register(
        nameof(TitleBar), typeof(bool), typeof(PanelImageLayer), new FrameworkPropertyMetadata(false, MappingChanged));
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
        nameof(Radius), typeof(double), typeof(PanelImageLayer), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    public string? Table { get => (string?)GetValue(TableProperty); set => SetValue(TableProperty, value); }
    public int Id { get => (int)GetValue(IdProperty); set => SetValue(IdProperty, value); }
    public bool WholePage { get => (bool)GetValue(WholePageProperty); set => SetValue(WholePageProperty, value); }
    public bool TitleBar { get => (bool)GetValue(TitleBarProperty); set => SetValue(TitleBarProperty, value); }
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    private ImageBrush? _brush;
    public PanelImageLayer()
    {
        IsHitTestVisible = false;
        Focusable = false;
        Loaded += (_, _) =>
        {
            WeakEventManager<PanelBackground, EventArgs>.AddHandler(PanelBackground.Current, nameof(PanelBackground.Changed), BackgroundChanged);
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            WeakEventManager<PanelBackground, EventArgs>.RemoveHandler(PanelBackground.Current, nameof(PanelBackground.Changed), BackgroundChanged);
            _brush = null;
        };
    }

    private static void MappingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((PanelImageLayer)d).Refresh();
    private void BackgroundChanged(object? sender, EventArgs e) => Refresh();
    private void Refresh()
    {
        _brush = PanelBackground.Current.CreateBrush(Table, Id, WholePage, TitleBar);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (_brush == null || RenderSize.Width <= 0 || RenderSize.Height <= 0) return;
        double radius = Math.Max(0, Radius);
        drawingContext.DrawRoundedRectangle(_brush, null, new Rect(RenderSize), radius, radius);
    }
}