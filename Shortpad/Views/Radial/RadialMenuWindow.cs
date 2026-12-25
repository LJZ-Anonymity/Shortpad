using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Shortpad.Helpers.Common;
using Shortpad.Services.Radial;

namespace Shortpad.Views.Radial;

// Presentation only. The input adapter supplies a frozen desktop-DIP anchor and token.
internal sealed class RadialMenuWindow : Window
{
    private readonly RadialMenuSurface surface;
    private readonly long token;

    internal RadialMenuWindow(long token, RadialLayout layout, Point desktopAnchor)
    {
        this.token = token;
        Width = Height = RadialMenuSurface.SizeDip;
        Left = desktopAnchor.X - Width / 2;
        Top = desktopAnchor.Y - Height / 2;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        surface = new RadialMenuSurface(layout);
        Content = surface;
    }

    internal void Preview(RadialUpdate update)
    {
        if (update.Token != token) return;
        surface.Highlight = update.Status == RadialStatus.Tracking ? update.Direction : null;
        surface.InvalidateVisual();
    }
}

internal sealed class RadialMenuSurface(RadialLayout layout) : FrameworkElement
{
    internal const double SizeDip = 300;
    internal RadialDirection? Highlight { get; set; }
    private static readonly Brush Normal = Frozen(Color.FromArgb(238, 37, 39, 44));
    private static readonly Brush Selected = Frozen(Color.FromRgb(0, 95, 184));
    private static readonly Brush Inactive = Frozen(Color.FromArgb(210, 49, 50, 53));
    private static readonly Pen Edge = new(Frozen(Color.FromRgb(105, 108, 115)), 1);
    private static readonly Brush Text = Brushes.White;
    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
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
            dc.DrawGeometry(action == null ? Inactive : Highlight == (RadialDirection)i ? Selected : Normal, Edge, geometry);
            string label = action?.Title ?? "—";
            var text = new FormattedText(label, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 12, Text, VisualTreeHelper.GetDpi(this).PixelsPerDip)
            {
                MaxTextWidth = 74, MaxTextHeight = 30, Trimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center
            };
            var pos = At(center, 96, i * Math.PI / 4);
            dc.DrawText(text, new Point(pos.X - 37, pos.Y - text.Height / 2));
        }
    }
}
