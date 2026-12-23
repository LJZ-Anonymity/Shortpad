using System.Windows;
using System.Windows.Media;
using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace Shortpad.UI.Media;

/// <summary>
/// Lucide SVG geometry, rendered natively by WPF without decoding a bitmap.
/// Source: https://github.com/lucide-icons/lucide/tree/main/icons
/// License: ISC; Feather-derived icons also MIT (see THIRD_PARTY_LICENSES.md).
/// </summary>
public static class LucideIcons
{
    // Preserve the SVG's 24 x 24 viewBox, 2-unit rounded stroke and transparent fill.
    // The opaque black stroke also serves as the mask used by IconImage.
    public static DrawingImage Plus { get; } = Create(
        Geometry.Parse("M5,12 L19,12 M12,5 L12,19"));

    public static DrawingImage Search { get; } = Create(
        Geometry.Parse("M21,21 L16.66,16.66"),
        new EllipseGeometry(new Point(11, 11), 8, 8));

    public static DrawingImage Ellipsis { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 1, 1),
        new EllipseGeometry(new Point(19, 12), 1, 1),
        new EllipseGeometry(new Point(5, 12), 1, 1));

    public static DrawingImage X { get; } = Create(
        Geometry.Parse("M18,6 L6,18 M6,6 L18,18"));

    private static DrawingImage Create(params Geometry[] paths)
    {
        var pen = new Pen(Brushes.Black, 2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();

        var drawing = new DrawingGroup();
        // A transparent drawing retains the original SVG viewport and padding.
        drawing.Children.Add(new GeometryDrawing(
            Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        foreach (var path in paths)
            drawing.Children.Add(new GeometryDrawing(null, pen, path));

        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}
