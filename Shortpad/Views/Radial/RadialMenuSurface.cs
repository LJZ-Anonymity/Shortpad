using Shortpad.Services.Radial;
using Shortpad.UI.Converters;
using System.Globalization;
using System.Windows.Media;
using System.Windows;
using Shortpad.Input;

namespace Shortpad.Views.Radial;

// Presentation only. The input adapter supplies a frozen desktop-DIP anchor and token.
internal sealed class RadialMenuSurface(RadialLayout layout) : FrameworkElement
{
    internal const double SizeDip = RadialGeometry.ReferenceDiameter;
    private RadialLayout currentLayout = layout;
    private double labelSize = 12;
    internal void SetAppearance(double diameter, double fontSize)
    {
        labelSize = fontSize * SizeDip / diameter;
        InvalidateVisual();
    }
    internal Func<RadialActionRef, ImageSource?>? IconResolver { get; set; }
    internal void SetLayout(RadialLayout value) { currentLayout = value; InvalidateVisual(); }
    internal RadialDirection? Highlight { get; set; }
    internal int HighlightRing { get; set; }
    internal bool ExtendedVisible { get; set; }
    internal bool EditMode { get; set; }
    private static DependencyProperty ThemeColor(string name, Color fallback) =>
        DependencyProperty.Register(name, typeof(Color), typeof(RadialMenuSurface),
            new FrameworkPropertyMetadata(fallback, FrameworkPropertyMetadataOptions.AffectsRender));
    private static readonly DependencyProperty CardColor = ThemeColor("Card", Color.FromRgb(41, 41, 41));
    private static readonly DependencyProperty BackgroundColor = ThemeColor("Surface", Color.FromRgb(32, 32, 32));
    private static readonly DependencyProperty BorderColor = ThemeColor("Edge", Color.FromRgb(61, 61, 61));
    private static readonly DependencyProperty TextColor = ThemeColor("Text", Colors.White);
    private static readonly DependencyProperty SelectedColor = ThemeColor("Selected", Color.FromRgb(50, 108, 243));

    internal void UseTheme()
    {
        SetResourceReference(CardColor, "SettingsCardColor");
        SetResourceReference(BackgroundColor, "SettingsBackgroundColor");
        SetResourceReference(BorderColor, "SettingsBorderColor");
        SetResourceReference(TextColor, "SettingsTextColor");
        SetResourceReference(SelectedColor, "AccentColor");
    }

    private static Brush Frozen(Color color, byte? alpha = null)
    {
        if (alpha.HasValue) color.A = alpha.Value;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        double scale = Math.Min(ActualWidth, ActualHeight) / SizeDip;
        dc.PushTransform(new ScaleTransform(scale, scale));
        var normal = Frozen((Color)GetValue(CardColor), 245);
        var inactive = Frozen((Color)GetValue(BackgroundColor), 225);
        var selected = Frozen((Color)GetValue(SelectedColor));
        var textBrush = Frozen((Color)GetValue(TextColor));
        var edge = new Pen(Frozen((Color)GetValue(BorderColor)), 1);
        var center = new Point(SizeDip / 2, SizeDip / 2);
        static Point At(Point c, double radius, double angle) =>
            new(c.X + radius * Math.Sin(angle), c.Y - radius * Math.Cos(angle));
        int rings = EditMode || ExtendedVisible ? RadialGeometry.RingCount : 2;
        for (int ring = 0; ring < rings; ring++)
        for (int i = 0; i < RadialGeometry.Directions; i++)
        {
            double a = (i - 0.5) * Math.PI / 4, b = (i + 0.5) * Math.PI / 4;
            double inner = RadialGeometry.Radius(ring), outer = RadialGeometry.Radius(ring + 1);
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(At(center, inner, a), true, true);
                g.LineTo(At(center, outer, a), true, false);
                g.ArcTo(At(center, outer, b), new Size(outer, outer), 0, false, SweepDirection.Clockwise, true, false);
                g.LineTo(At(center, inner, b), true, false);
                g.ArcTo(At(center, inner, a), new Size(inner, inner), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            geometry.Freeze();
            var action = currentLayout.Slots.ElementAtOrDefault(ring * RadialGeometry.Directions + i);
            bool highlighted = Highlight == (RadialDirection)i && HighlightRing == ring;
            dc.DrawGeometry(highlighted ? selected : ring == 2 || action == null ? inactive : normal, edge, geometry);
            var foreground = highlighted ? Brushes.White : textBrush;
            var pos = At(center, (inner + outer) / 2, i * Math.PI / 4);
            var icon = action == null ? null : IconResolver?.Invoke(action);
            double iconSize = icon == null ? 0 : Math.Min(18, (outer - inner) * 0.42);
            double textWidth = Math.Min(74, (inner + outer) * 0.33);
            var text = new FormattedText(action?.Title ?? "—", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), labelSize, foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                MaxTextWidth = textWidth, MaxTextHeight = Math.Max(8, outer - inner - iconSize - 4),
                Trimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center
            };
            double gap = icon == null ? 0 : 2;
            double top = pos.Y - (iconSize + gap + text.Height) / 2;
            if (icon != null)
            {
                var rect = new Rect(pos.X - iconSize / 2, top, iconSize, iconSize);
                if (IsLucideIconConverter.IsBuiltIn(icon))
                {
                    dc.PushOpacityMask(new ImageBrush(icon) { Stretch = Stretch.Uniform });
                    dc.DrawRectangle(foreground, null, rect);
                    dc.Pop();
                }
                else
                {
                    double ratio = icon.Width > 0 && icon.Height > 0 ? icon.Width / icon.Height : 1;
                    double w = ratio >= 1 ? iconSize : iconSize * ratio;
                    double h = ratio >= 1 ? iconSize / ratio : iconSize;
                    dc.DrawImage(icon, new Rect(rect.X + (iconSize - w) / 2, rect.Y + (iconSize - h) / 2, w, h));
                }
            }
            dc.DrawText(text, new Point(pos.X - textWidth / 2, top + iconSize + gap));
        }
        dc.Pop();
    }
}