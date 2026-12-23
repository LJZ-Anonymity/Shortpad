using Shortpad.UI.Media;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Shortpad.Tests;

[Collection(WpfCollection.Name)]
public sealed class LucideIconsTests
{
    [Theory]
    [InlineData("Plus", "button_add_scene.png")]
    [InlineData("Search", "button_search.png")]
    [InlineData("Ellipsis", "button_more.png")]
    [InlineData("X", "button_close.png")]
    public void DrawsOriginalShapeAndScalesToHighDpi(string iconName, string legacyFile)
    {
        WpfTestHost.Run(() =>
        {
            var vector = Assert.IsType<DrawingImage>(
                typeof(LucideIcons).GetProperty(iconName)!.GetValue(null));
            Assert.True(vector.IsFrozen);
            Assert.Equal(24d, vector.Width);
            Assert.Equal(24d, vector.Height);

            var legacy = new BitmapImage(new Uri(
                $"pack://application:,,,/Shortpad;component/Resources/Images/Buttons/{legacyFile}"));
            byte[] rasterPixels = Draw(legacy, 96);
            byte[] vectorPixels = Draw(vector, 96);
            int union = 0, intersection = 0;
            for (int i = 3; i < vectorPixels.Length; i += 4)
            {
                bool old = rasterPixels[i] >= 128;
                bool current = vectorPixels[i] >= 128;
                if (old || current) union++;
                if (old && current) intersection++;
            }
            Assert.True(union > 0);
            Assert.True(intersection / (double)union >= 0.70,
                $"Shape overlap for {iconName}: {intersection}/{union}");

            // At 200% DPI, a 24-DIP vector is redrawn into 48x48 device pixels.
            // Verify that the same ImageBrush opacity-mask mechanism retains
            // the original viewport and recolors the stroke rather than its background.
            byte[] scaled = Draw(vector, 192, Brushes.Red);
            Assert.Equal(48 * 48 * 4, scaled.Length);
            Assert.Equal(0, scaled[3]);
            int opaque = 0;
            for (int i = 0; i < scaled.Length; i += 4)
            {
                if (scaled[i + 3] < 250) continue;
                Assert.Equal((byte)0, scaled[i]);
                Assert.Equal((byte)0, scaled[i + 1]);
                // Pbgra32 stores premultiplied channels, so a red pixel
                // on an antialiased edge has red == alpha, not 255.
                Assert.Equal(scaled[i + 3], scaled[i + 2]);
                opaque++;
            }
            Assert.True(opaque > 0);
        });
    }

    private static byte[] Draw(ImageSource source, int dpi, Brush? tint = null)
    {
        var visual = new DrawingVisual();
        var bounds = new Rect(0, 0, 24, 24);
        using (var context = visual.RenderOpen())
        {
            if (tint is null)
                context.DrawImage(source, bounds);
            else
            {
                context.PushOpacityMask(new ImageBrush(source) { Stretch = Stretch.Uniform });
                context.DrawRectangle(tint, null, bounds);
                context.Pop();
            }
        }

        int size = 24 * dpi / 96;
        var bitmap = new RenderTargetBitmap(size, size, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[size * size * 4];
        bitmap.CopyPixels(pixels, size * 4, 0);
        return pixels;
    }
}
