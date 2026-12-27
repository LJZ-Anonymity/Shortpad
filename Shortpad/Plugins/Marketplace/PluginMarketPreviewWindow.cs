using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using FormsScreen = System.Windows.Forms.Screen;
using DrawingPoint = System.Drawing.Point;

namespace Shortpad.Plugins.Marketplace;

/// <summary>An independent, manually closed panel for the public plugin catalog.</summary>
internal sealed class PluginMarketPreviewWindow : Window
{
    private const string Website = "https://ljz-anonymity.github.io/Shortpad/plugins/";
    private readonly PluginMarketPreview preview = new();
    internal event Action<MarketEntry>? AddRequested;

    internal PluginMarketPreviewWindow(FrameworkElement panel)
    {
        Title = "Shortpad · 插件市场";
        Width = 330;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
        Content = preview;
        SetBinding(MaxHeightProperty, new Binding(nameof(ActualHeight)) { Source = panel });

        preview.CloseRequested += (_, _) => Close();
        preview.AddRequested += entry => AddRequested?.Invoke(entry);
        preview.MarketRequested += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(Website) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                MessageBox.Show(this, "无法打开官网。\n" + ex.Message, "插件市场", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        Loaded += async (_, _) => await preview.LoadAsync();
        Closed += (_, _) => preview.CancelLoading();
        PlaceBeside(panel);
    }

    private void PlaceBeside(FrameworkElement panel)
    {
        var source = PresentationSource.FromVisual(panel);
        if (source?.CompositionTarget is not { } target || panel.ActualHeight <= 0) return;
        var fromDevice = target.TransformFromDevice;
        var toDevice = target.TransformToDevice;
        Point origin = panel.PointToScreen(new Point(0, 0));
        Point right = panel.PointToScreen(new Point(panel.ActualWidth, 0));
        var screen = FormsScreen.FromPoint(new DrawingPoint((int)origin.X, (int)origin.Y)).WorkingArea;
        double width = toDevice.Transform(new Vector(Width + 6, 0)).X;
        double x = right.X + toDevice.Transform(new Vector(6, 0)).X;
        if (x + width > screen.Right) x = origin.X - width;
        x = Math.Clamp(x, screen.Left, Math.Max(screen.Left, screen.Right - width));
        double y = Math.Clamp(origin.Y, screen.Top, Math.Max(screen.Top, screen.Bottom -
            toDevice.Transform(new Vector(0, panel.ActualHeight)).Y));
        Point position = fromDevice.Transform(new Point(x, y));
        Left = position.X;
        Top = position.Y;
    }
}
