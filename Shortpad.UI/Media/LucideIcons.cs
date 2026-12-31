using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using System.Windows.Media;
using System.Windows;

namespace Shortpad.UI.Media;

/// <summary>
/// 以 WPF 原生方式渲染的 Lucide SVG 几何图形，无需解码位图。
/// Source: https://github.com/lucide-icons/lucide/tree/main/icons
/// 许可证：ISC；源自 Feather 的图标同时采用 MIT（见 THIRD_PARTY_LICENSES.md）。
/// </summary>
public static class LucideIcons
{
    // Lucide 图标（ISC）；见 THIRD_PARTY_LICENSES.md。
    public static DrawingImage Palette { get; } = Create(
        Geometry.Parse("M12 22a10 10 0 1 1 10-10c0 2.8-2.2 5-5 5h-1.8a2 2 0 0 0-1.6 3.2A1.2 1.2 0 0 1 12 22z"),
        new EllipseGeometry(new Point(7.5, 10.5), 0.5, 0.5),
        new EllipseGeometry(new Point(10, 7), 0.5, 0.5),
        new EllipseGeometry(new Point(15, 7), 0.5, 0.5),
        new EllipseGeometry(new Point(17.5, 10.5), 0.5, 0.5));

    public static DrawingImage ScrollText { get; } = Create(
        Geometry.Parse("M8 3h11a3 3 0 0 1 3 3v2h-5V6a3 3 0 0 0-6 0v12a3 3 0 0 1-6 0v-2H2v2a3 3 0 0 0 3 3h12"),
        Geometry.Parse("M14 8h1 M14 12h4 M14 16h4"));

    public static DrawingImage FileOutput { get; } = Create(
        Geometry.Parse("M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z M14 2v6h6"),
        Geometry.Parse("M8 15h8 M13 12l3 3-3 3"));

    public static DrawingImage Fingerprint { get; } = Create(
        Geometry.Parse("M2 12a10 10 0 0 1 20 0 M5 16c1-2 1-3 1-4a6 6 0 0 1 12 0c0 4-1 7-2 9"),
        Geometry.Parse("M8 20c3-4 3-6 3-8a1 1 0 0 1 2 0c0 4-1 7-3 10 M20 15c0 3-1 5-2 7"));

    public static DrawingImage Type { get; } = Create(
        Geometry.Parse("M4 7V4h16v3 M9 20h6 M12 4v16"));

    public static DrawingImage Workflow { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 7, 6), 1, 1),
        new RectangleGeometry(new Rect(14, 15, 7, 6), 1, 1),
        Geometry.Parse("M6.5 9v5a4 4 0 0 0 4 4H14 M17.5 15v-5a4 4 0 0 0-4-4H10"));

    // 保留 SVG 的 24 x 24 viewBox、2 单位圆角描边和透明填充。
    // 不透明黑色描边同时作为 IconImage 使用的蒙版。
    public static DrawingImage Plus { get; } = Create(
        Geometry.Parse("M5,12 L19,12 M12,5 L12,19"));

    // Lucide square-terminal（ISC），24 × 24 viewBox。
    public static DrawingImage SquareTerminal { get; } = Create(
        new RectangleGeometry(new Rect(2, 4, 20, 16), 2, 2),
        Geometry.Parse("M6 8 l4 4 -4 4 M12 16 h6"));

    public static DrawingImage Search { get; } = Create(
        Geometry.Parse("M21,21 L16.66,16.66"),
        new EllipseGeometry(new Point(11, 11), 8, 8));

    public static DrawingImage Ellipsis { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 1, 1),
        new EllipseGeometry(new Point(19, 12), 1, 1),
        new EllipseGeometry(new Point(5, 12), 1, 1));

    public static DrawingImage X { get; } = Create(
        Geometry.Parse("M18,6 L6,18 M6,6 L18,18"));

    public static DrawingImage Files { get; } = Create(
        Geometry.Parse("M15 2h-4a2 2 0 0 0-2 2v11a2 2 0 0 0 2 2h8a2 2 0 0 0 2-2V8"),
        Geometry.Parse("M16.706 2.706A2.4 2.4 0 0 0 15 2v5a1 1 0 0 0 1 1h5a2.4 2.4 0 0 0-.706-1.706z"),
        Geometry.Parse("M5 7a2 2 0 0 0-2 2v11a2 2 0 0 0 2 2h8a2 2 0 0 0 1.732-1"));

    public static DrawingImage Scissors { get; } = Create(
        new EllipseGeometry(new Point(6, 6), 3, 3),
        Geometry.Parse("M8.12 8.12 12 12"),
        Geometry.Parse("M20 4 8.12 15.88"),
        new EllipseGeometry(new Point(6, 18), 3, 3),
        Geometry.Parse("M14.8 14.8 20 20"));

    public static DrawingImage Pencil { get; } = Create(
        Geometry.Parse("M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32a2 2 0 0 0 .83-.497z"),
        Geometry.Parse("m15 5 4 4"));

    public static DrawingImage FileInput { get; } = Create(
        Geometry.Parse("M14 2v5a1 1 0 0 0 1 1h5"),
        Geometry.Parse("M4 11V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.706.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2v-1"),
        Geometry.Parse("M4 15h8"),
        Geometry.Parse("m9 18 3-3-3-3"));

    public static DrawingImage File { get; } = Create(
        Geometry.Parse("M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z"),
        Geometry.Parse("M14 2v5a1 1 0 0 0 1 1h5"));

    public static DrawingImage FolderOpen { get; } = Create(
        Geometry.Parse("m6 14 1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2"));

    public static DrawingImage Tv { get; } = Create(
        new RectangleGeometry(new Rect(2, 7, 20, 15), 2, 2),
        Geometry.Parse("M17 2l-5 5-5-5"));

    public static DrawingImage Globe { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 10, 10),
        Geometry.Parse("M12 2a14.5 14.5 0 0 0 0 20 14.5 14.5 0 0 0 0-20"),
        Geometry.Parse("M2 12h20"));

    public static DrawingImage Link { get; } = Create(
        Geometry.Parse("m11 6 1.5-1.5a5 5 0 0 1 8.415 3.51A5 5 0 0 1 19.5 11.5L18 13"),
        Geometry.Parse("m13 18-1.5 1.5a5 5 0 0 1-8.415-3.51A5 5 0 0 1 4.5 12.5L6 11"),
        Geometry.Parse("m9 15 6-6"));

    public static DrawingImage ClipboardPaste { get; } = Create(
        Geometry.Parse("M12 14h8"),
        Geometry.Parse("M16 4h2a2 2 0 0 1 2 2v2.37"),
        Geometry.Parse("m17 17 3-3-3-3"),
        Geometry.Parse("M8 4H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-.37"),
        new RectangleGeometry(new Rect(8, 2, 8, 4), 1, 1));

    public static DrawingImage FilePlay { get; } = Create(
        Geometry.Parse("M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z"),
        Geometry.Parse("M14 2v5a1 1 0 0 0 1 1h5"),
        Geometry.Parse("M15.033 13.44a.647.647 0 0 1 0 1.12l-4.065 2.352a.645.645 0 0 1-.968-.56v-4.704a.645.645 0 0 1 .967-.56z"));

    public static DrawingImage AppWindow { get; } = Create(
        new RectangleGeometry(new Rect(2, 4, 20, 16), 2, 2),
        Geometry.Parse("M14 4v4"),
        Geometry.Parse("M18 4v4"),
        Geometry.Parse("M2 8h20"));

    public static DrawingImage ClipboardList { get; } = Create(
        new RectangleGeometry(new Rect(8, 2, 8, 4), 1, 1),
        Geometry.Parse("M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"),
        Geometry.Parse("M12 11h4"),
        Geometry.Parse("M12 16h4"),
        Geometry.Parse("M8 11h.01"),
        Geometry.Parse("M8 16h.01"));

    public static DrawingImage CirclePlus { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 10, 10),
        Geometry.Parse("M8 12h8"),
        Geometry.Parse("M12 8v8"));

    public static DrawingImage Trash2 { get; } = Create(
        Geometry.Parse("M3 6h18"),
        Geometry.Parse("M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6"),
        Geometry.Parse("M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2"),
        new LineGeometry(new Point(10, 11), new Point(10, 17)),
        new LineGeometry(new Point(14, 11), new Point(14, 17)));

    public static DrawingImage Move { get; } = Create(
        Geometry.Parse("M12 2v20"),
        Geometry.Parse("m15 19-3 3-3-3"),
        Geometry.Parse("m19 9 3 3-3 3"),
        Geometry.Parse("M2 12h20"),
        Geometry.Parse("m5 9-3 3 3 3"),
        Geometry.Parse("m9 5 3-3 3 3"));

    public static DrawingImage SquarePen { get; } = Create(
        Geometry.Parse("M12 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7"),
        Geometry.Parse("M18.375 2.625a1 1 0 0 1 3 3l-9.013 9.014a2 2 0 0 1-.853.505l-2.873.84a.5.5 0 0 1-.62-.62l.84-2.873a2 2 0 0 1 .506-.852z"));

    public static DrawingImage SquareChevronUp { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 18, 18), 2, 2),
        Geometry.Parse("m8 14 4-4 4 4"));

    public static DrawingImage CircleChevronUp { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 10, 10),
        Geometry.Parse("m8 14 4-4 4 4"));

    public static DrawingImage ArrowUpToLine { get; } = Create(
        Geometry.Parse("M5 3h14"),
        Geometry.Parse("m18 13-6-6-6 6"),
        Geometry.Parse("M12 7v14"));

    public static DrawingImage Image { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 18, 18), 2, 2),
        new EllipseGeometry(new Point(9, 9), 2, 2),
        Geometry.Parse("m21 15-3.086-3.086a2 2 0 0 0-2.828 0L6 21"));

    public static DrawingImage Info { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 10, 10),
        Geometry.Parse("M12 16v-4"),
        Geometry.Parse("M12 8h.01"));

    public static DrawingImage ExternalLink { get; } = Create(
        Geometry.Parse("M13 5h6v6 M19 5 9 15"),
        Geometry.Parse("M19 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2h6"));

    public static DrawingImage SquareArrowUp { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 18, 18), 2, 2),
        Geometry.Parse("m16 12-4-4-4 4"),
        Geometry.Parse("M12 16V8"));

    public static DrawingImage SquareArrowRightExit { get; } = Create(
        Geometry.Parse("M11 12h10"),
        Geometry.Parse("m17 16 4-4-4-4"),
        Geometry.Parse("M21 6.33V5a2 2 0 0 0-2-2H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-1.33"));

    public static DrawingImage RotateCw { get; } = Create(
        Geometry.Parse("M21 12a9 9 0 1 1-9-9c2.52 0 4.93 1 6.74 2.74L21 8"),
        Geometry.Parse("M21 3v5h-5"));

    public static DrawingImage SunMoon { get; } = Create(
        Geometry.Parse("M12 2v2"),
        Geometry.Parse("M14.837 16.385a6 6 0 1 1-7.223-7.222c.624-.147.97.66.715 1.248a4 4 0 0 0 5.26 5.259c.589-.255 1.396.09 1.248.715"),
        Geometry.Parse("M16 12a4 4 0 0 0-4-4"),
        Geometry.Parse("m19 5-1.256 1.256"),
        Geometry.Parse("M20 12h2"));

    public static DrawingImage Grip { get; } = Create(
        new EllipseGeometry(new Point(12, 5), 1, 1),
        new EllipseGeometry(new Point(19, 5), 1, 1),
        new EllipseGeometry(new Point(5, 5), 1, 1),
        new EllipseGeometry(new Point(12, 12), 1, 1),
        new EllipseGeometry(new Point(19, 12), 1, 1),
        new EllipseGeometry(new Point(5, 12), 1, 1),
        new EllipseGeometry(new Point(12, 19), 1, 1),
        new EllipseGeometry(new Point(19, 19), 1, 1),
        new EllipseGeometry(new Point(5, 19), 1, 1));

    public static DrawingImage LayoutGrid { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 7, 7), 1, 1),
        new RectangleGeometry(new Rect(14, 3, 7, 7), 1, 1),
        new RectangleGeometry(new Rect(14, 14, 7, 7), 1, 1),
        new RectangleGeometry(new Rect(3, 14, 7, 7), 1, 1));

    public static DrawingImage Monitor { get; } = Create(
        new RectangleGeometry(new Rect(2, 3, 20, 14), 2, 2),
        new LineGeometry(new Point(8, 21), new Point(16, 21)),
        new LineGeometry(new Point(12, 17), new Point(12, 21)));

    public static DrawingImage Grid3x3 { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 18, 18), 2, 2),
        Geometry.Parse("M3 9h18"),
        Geometry.Parse("M3 15h18"),
        Geometry.Parse("M9 3v18"),
        Geometry.Parse("M15 3v18"));

    public static DrawingImage LockKeyhole { get; } = Create(
        new EllipseGeometry(new Point(12, 16), 1, 1),
        new RectangleGeometry(new Rect(3, 10, 18, 12), 2, 2),
        Geometry.Parse("M7 10V7a5 5 0 0 1 10 0v3"));

    public static DrawingImage PanelBottomDashed { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 18, 18), 2, 2),
        Geometry.Parse("M14 15h1"),
        Geometry.Parse("M19 15h2"),
        Geometry.Parse("M3 15h2"),
        Geometry.Parse("M9 15h1"));

    public static DrawingImage LockKeyholeOpen { get; } = Create(
        new EllipseGeometry(new Point(12, 16), 1, 1),
        new RectangleGeometry(new Rect(3, 10, 18, 12), 2, 2),
        Geometry.Parse("M7 10V7a5 5 0 0 1 9.33-2.5"));

    public static DrawingImage Shirt { get; } = Create(
        Geometry.Parse("M20.38 3.46 16 2a4 4 0 0 1-8 0L3.62 3.46a2 2 0 0 0-1.34 2.23l.58 3.47a1 1 0 0 0 .99.84H6v10c0 1.1.9 2 2 2h8a2 2 0 0 0 2-2V10h2.15a1 1 0 0 0 .99-.84l.58-3.47a2 2 0 0 0-1.34-2.23"));

    public static DrawingImage SlidersHorizontal { get; } = Create(
        Geometry.Parse("M10 5H3"),
        Geometry.Parse("M12 19H3"),
        Geometry.Parse("M14 3v4"),
        Geometry.Parse("M16 17v4"),
        Geometry.Parse("M21 12h-9"),
        Geometry.Parse("M21 19h-5"),
        Geometry.Parse("M21 5h-7"),
        Geometry.Parse("M8 10v4"),
        Geometry.Parse("M8 12H3"));

    public static DrawingImage Ban { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 10, 10),
        Geometry.Parse("M4.929 4.929 19.07 19.071"));

    public static DrawingImage Smartphone { get; } = Create(
        new RectangleGeometry(new Rect(6, 2, 12, 20), 2, 2),
        Geometry.Parse("M12 18h.01"));

    public static DrawingImage Pause { get; } = Create(
        new RectangleGeometry(new Rect(14, 3, 5, 18), 1, 1),
        new RectangleGeometry(new Rect(5, 3, 5, 18), 1, 1));

    public static DrawingImage Play { get; } = Create(
        Geometry.Parse("M5 5a2 2 0 0 1 3.008-1.728l11.997 6.998a2 2 0 0 1 .003 3.458l-12 7A2 2 0 0 1 5 19z"));

    public static DrawingImage Crosshair { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 10, 10),
        new LineGeometry(new Point(22, 12), new Point(18, 12)),
        new LineGeometry(new Point(6, 12), new Point(2, 12)),
        new LineGeometry(new Point(12, 6), new Point(12, 2)),
        new LineGeometry(new Point(12, 22), new Point(12, 18)));

    public static DrawingImage MessageCircleExclamationPoint { get; } = Create(
        Geometry.Parse("M2.992 16.342a2 2 0 0 1 .094 1.167l-1.065 3.29a1 1 0 0 0 1.236 1.168l3.413-.998a2 2 0 0 1 1.099.092 10 10 0 1 0-4.777-4.719"),
        Geometry.Parse("M12 8v4"),
        Geometry.Parse("M12 16h.01"));

    public static DrawingImage Settings { get; } = Create(
        Geometry.Parse("M9.671 4.136a2.34 2.34 0 0 1 4.659 0 2.34 2.34 0 0 0 3.319 1.915 2.34 2.34 0 0 1 2.33 4.033 2.34 2.34 0 0 0 0 3.831 2.34 2.34 0 0 1-2.33 4.033 2.34 2.34 0 0 0-3.319 1.915 2.34 2.34 0 0 1-4.659 0 2.34 2.34 0 0 0-3.32-1.915 2.34 2.34 0 0 1-2.33-4.033 2.34 2.34 0 0 0 0-3.831A2.34 2.34 0 0 1 6.35 6.051a2.34 2.34 0 0 0 3.319-1.915"),
        new EllipseGeometry(new Point(12, 12), 3, 3));

    public static DrawingImage Radar { get; } = Create(
        new EllipseGeometry(new Point(12, 12), 10, 10),
        new EllipseGeometry(new Point(12, 12), 6, 6),
        new EllipseGeometry(new Point(12, 12), 2, 2),
        Geometry.Parse("M12,12 L19,5"));
    public static DrawingImage Puzzle { get; } = Create(
        Geometry.Parse("M19,13 L19,19 Q19,21 17,21 L13,21 L13,18 C13,16 9,16 9,18 L9,21 L5,21 Q3,21 3,19 L3,13 L6,13 C8,13 8,9 6,9 L3,9 L3,5 Q3,3 5,3 L9,3 L9,6 C9,8 13,8 13,6 L13,3 L17,3 Q19,3 19,5 L19,9 L22,9 C24,9 24,13 22,13 Z"));
    public static DrawingImage Keyboard { get; } = Create(
        new RectangleGeometry(new Rect(2, 5, 20, 14), 2, 2),
        Geometry.Parse("M6,9 h.01 M10,9 h.01 M14,9 h.01 M18,9 h.01 M6,12 h.01 M10,12 h.01 M14,12 h.01 M18,12 h.01 M8,15 h8"));
    public static DrawingImage Panels { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 18, 18), 2, 2),
        Geometry.Parse("M3,9 H21 M9,9 V21"));
    public static DrawingImage ImageRefresh { get; } = Create(
        new RectangleGeometry(new Rect(3, 3, 18, 18), 2, 2),
        new EllipseGeometry(new Point(8.5, 8.5), 1.5, 1.5),
        Geometry.Parse("M21,15 L16,10 L5,21"));

    private static DrawingImage Create(params Geometry[] paths)
    {
        var pen = new Pen(Brushes.Black, 2)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        pen.Freeze();

        var drawing = new DrawingGroup { ClipGeometry = new RectangleGeometry(new Rect(0, 0, 24, 24)) };
        // 透明绘图保留原始 SVG 视口与留白。
        drawing.Children.Add(new GeometryDrawing(
            Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        foreach (var path in paths)
            drawing.Children.Add(new GeometryDrawing(null, pen, path));

        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}
