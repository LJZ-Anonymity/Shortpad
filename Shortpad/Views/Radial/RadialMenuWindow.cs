using Shortpad.Services.Radial;
using System.Globalization;
using System.Windows.Media;
using System.Windows;
using Shortpad.Input;

namespace Shortpad.Views.Radial;

// Presentation only. The input adapter supplies a frozen desktop-DIP anchor and token.
internal sealed class RadialMenuWindow : Window
{
    private readonly RadialMenuSurface surface;
    private readonly long token;

    internal RadialMenuWindow(long token, RadialLayout layout, Point desktopAnchor, double diameter = 300, double fontSize = 12,
        Func<RadialActionRef, ImageSource?>? iconResolver = null)
    {
        this.token = token;
        Width = Height = diameter;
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
        surface = new RadialMenuSurface(layout) { IconResolver = iconResolver };
        surface.SetAppearance(diameter, fontSize);
        surface.UseTheme();
        Content = surface;
    }

    internal void Preview(RadialUpdate update)
    {
        if (update.Token != token) return;
        surface.Highlight = update.Status == RadialStatus.Tracking ? update.Direction : null;
        surface.HighlightRing = update.Ring;
        surface.ExtendedVisible = update.Status == RadialStatus.Tracking && update.ExtendedVisible;
        surface.InvalidateVisual();
    }
}