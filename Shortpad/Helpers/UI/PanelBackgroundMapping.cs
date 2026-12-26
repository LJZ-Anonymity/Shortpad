using System.Windows.Media;
using System.Windows;

namespace Shortpad.Helpers.UI;

// Coordinates are DIPs in the MainWindow image, never screen coordinates.
internal static class PanelBackgroundMapping
{
    internal static Rect? TitleViewbox(Rect image, Rect region, double height)
    {
        if (image.IsEmpty || region.IsEmpty || image.Width <= 0 || image.Height <= 0 ||
            region.Width <= 0 || region.Height < height || height <= 0 ||
            !double.IsFinite(image.Width + image.Height + region.X + region.Y + region.Width + region.Height + height)) return null;
        double y = region.Top - height >= image.Top ? region.Top - height : region.Top;
        var strip = new Rect(region.Left, y, region.Width, height);
        if (!image.Contains(strip)) return null;
        return new Rect((strip.X - image.X) / image.Width, (strip.Y - image.Y) / image.Height,
            strip.Width / image.Width, strip.Height / image.Height);
    }
    internal static Rect? Viewbox(Rect image, Rect region, int rows, int index,
        double buttonSize, bool wholePage)
    {
        if (image.IsEmpty || region.IsEmpty || image.Width <= 0 || image.Height <= 0 ||
            region.Width <= 0 || region.Height <= 0 || rows <= 0 ||
            !double.IsFinite(image.Width + image.Height + region.X + region.Y + region.Width + region.Height))
            return null;

        Rect area = region;
        if (!wholePage)
        {
            if (index < 0 || index >= rows * 4 || !double.IsFinite(buttonSize) || buttonSize <= 0)
                return null;
            double cellWidth = region.Width / 4, cellHeight = region.Height / rows;
            double width = Math.Min(buttonSize, cellWidth), height = Math.Min(buttonSize, cellHeight);
            area = new Rect(region.X + (index % 4 + .5) * cellWidth - width / 2,
                region.Y + (index / 4 + .5) * cellHeight - height / 2, width, height);
        }
        area.Intersect(image);
        if (area.IsEmpty || area.Width <= 0 || area.Height <= 0) return null;
        return new Rect((area.X - image.X) / image.Width, (area.Y - image.Y) / image.Height,
            area.Width / image.Width, area.Height / image.Height);
    }

    internal static bool TrySlot(int buttonId, int rows, int pageCount, out int index)
    {
        index = -1;
        if (buttonId < 0 || buttonId / 100 >= pageCount) return false;
        int row = buttonId % 100 / 10 - 1, column = buttonId % 10 - 1;
        if (row < 0 || row >= rows || column < 0 || column >= 4) return false;
        index = row * 4 + column;
        return true;
    }
}

internal sealed record PanelRegion(string Table, int Rows, int Pages, Rect Bounds);
internal sealed record PanelBackgroundSnapshot(ImageSource Source, double Opacity, Rect ImageBounds,
    double ButtonSize, PanelRegion Global, PanelRegion Common);

// One live snapshot for the resident panel. Consumers do not own or copy the image.
internal sealed class PanelBackground
{
    internal static PanelBackground Current { get; } = new();
    private PanelBackgroundSnapshot? _snapshot;
    public event EventHandler? Changed;

    internal void Publish(PanelBackgroundSnapshot? snapshot)
    {
        if (Equals(_snapshot, snapshot)) return;
        _snapshot = snapshot;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal ImageBrush? CreateBrush(string? table, int id, bool wholePage, bool titleBar = false)
    {
        if (_snapshot is not { } s || s.Opacity <= 0 || string.IsNullOrEmpty(table)) return null;
        var region = s.Global.Table == table ? s.Global : s.Common.Table == table ? s.Common : null;
        if (region == null) return null;
        int index = 0;
        if (wholePage ? id < 0 || id >= region.Pages :
            !PanelBackgroundMapping.TrySlot(id, region.Rows, region.Pages, out index)) return null;
        var viewbox = titleBar ? PanelBackgroundMapping.TitleViewbox(s.ImageBounds, region.Bounds, 31) :
            PanelBackgroundMapping.Viewbox(s.ImageBounds, region.Bounds, region.Rows, index, s.ButtonSize, wholePage);
        if (viewbox == null) return null;
        var brush = new ImageBrush(s.Source)
        {
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Viewbox = viewbox.Value,
            Stretch = Stretch.Fill,
            Opacity = s.Opacity
        };
        if (s.Source.IsFrozen && brush.CanFreeze) brush.Freeze();
        return brush;
    }
}