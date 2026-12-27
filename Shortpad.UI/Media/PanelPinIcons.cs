using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;
using System.Globalization;
using System.Windows.Media;
using System.Xml.Linq;
using System.Windows;
using System.IO;

namespace Shortpad.UI.Media;

/// <summary>Shortpad's original pin shapes, redrawn as SVG and rendered as frozen WPF vectors.</summary>
public static class PanelPinIcons
{
    public static DrawingImage Pin { get; } = Load("panel-pin.svg");
    public static DrawingImage Unpin { get; } = Load("panel-unpin.svg");

    private static DrawingImage Load(string name)
    {
        using Stream stream = typeof(PanelPinIcons).Assembly.GetManifestResourceStream("Shortpad.UI.Media.Icons." + name)
            ?? throw new InvalidOperationException("Missing pin icon: " + name);
        var svg = XDocument.Load(stream).Root ?? throw new InvalidOperationException("Invalid SVG.");
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 128, 128))));
        foreach (var path in svg.Elements())
        {
            var geometry = Geometry.Parse((string?)path.Attribute("d") ?? throw new InvalidOperationException("Missing path."));
            bool filled = (string?)path.Attribute("fill") != "none";
            Pen? pen = null;
            if (path.Attribute("stroke-width") is { } width)
            {
                pen = new Pen(Brushes.Black, double.Parse(width.Value, CultureInfo.InvariantCulture))
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
            }
            drawing.Children.Add(new GeometryDrawing(filled ? Brushes.Black : null, pen, geometry));
        }
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}