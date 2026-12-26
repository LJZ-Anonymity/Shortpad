using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Shortpad.Input;
using Shortpad.Services.Radial;

namespace Shortpad.Views.Radial;

// Presentation only. The input adapter supplies a frozen desktop-DIP anchor and token.
internal sealed class RadialMenuSurface(RadialLayout layout) : FrameworkElement
{
    internal const double SizeDip = 300;
    internal RadialDirection? Highlight { get; set; }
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
        var normal = Frozen((Color)GetValue(CardColor), 245);
        var inactive = Frozen((Color)GetValue(BackgroundColor), 225);
        var selected = Frozen((Color)GetValue(SelectedColor));
        var textBrush = Frozen((Color)GetValue(TextColor));
        var edge = new Pen(Frozen((Color)GetValue(BorderColor)), 1);
        var center = new Point(SizeDip / 2, SizeDip / 2);
        static Point At(Point c, double radius, double angle) =>
            new(c.X + radius * Math.Sin(angle), c.Y - radius * Math.Cos(angle));
        for (int i = 0; i < 8; i++)
        {
            double a = (i - 0.5) * Math.PI / 4, b = (i + 0.5) * Math.PI / 4;
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(At(center, 35, a), true, true);
                g.LineTo(At(center, 142, a), true, false);
                g.ArcTo(At(center, 142, b), new Size(142, 142), 0, false, SweepDirection.Clockwise, true, false);
                g.LineTo(At(center, 35, b), true, false);
                g.ArcTo(At(center, 35, a), new Size(35, 35), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            geometry.Freeze();
            var action = layout.Slots[i];
            bool highlighted = action != null && Highlight == (RadialDirection)i;
            dc.DrawGeometry(action == null ? inactive : highlighted ? selected : normal, edge, geometry);
            string label = action?.Title ?? "—";
            var text = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 12, highlighted ? Brushes.White : textBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                MaxTextWidth = 74, MaxTextHeight = 30, Trimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center
            };
            var pos = At(center, 96, i * Math.PI / 4);
            dc.DrawText(text, new Point(pos.X - 37, pos.Y - text.Height / 2));
        }
    }
}
