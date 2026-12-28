using System.Windows.Media.Imaging;
using Shortpad.UI.Converters;
using System.Windows.Media;
using Shortpad.Helpers.UI;
using Shortpad.Managers;
using Shortpad.UI.Media;
using System.Reflection;
using Shortpad.Models;
using System.Windows;
using Xunit;

namespace Shortpad.Tests;

[Collection(WpfCollection.Name)]
public sealed class LucideIconsTests
{
    [Fact]
    public void AllLucideIcons_AreFrozen24DipAndScaleToHighDpi()
    {
        WpfTestHost.Run(() =>
        {
            var properties = typeof(LucideIcons)
                .GetProperties(BindingFlags.Public | BindingFlags.Static)
                .Where(property => property.PropertyType == typeof(DrawingImage))
                .ToList();

            Assert.Equal(57, properties.Count);
            foreach (var property in properties)
            {
                var vector = Assert.IsType<DrawingImage>(property.GetValue(null));
                Assert.True(vector.IsFrozen, $"{property.Name} should be frozen");
                Assert.Equal(24d, vector.Width);
                Assert.Equal(24d, vector.Height);

                byte[] normal = Draw(vector, 96);
                Assert.True(CountVisible(normal) > 0, $"{property.Name} should draw visible pixels");

                // At 200% DPI the 24-DIP vector is redrawn into 48x48 device pixels.
                byte[] scaled = Draw(vector, 192, Brushes.Red);
                Assert.Equal(48 * 48 * 4, scaled.Length);
                Assert.Equal(0, scaled[3]);
                int opaque = 0;
                for (int i = 0; i < scaled.Length; i += 4)
                {
                    if (scaled[i + 3] < 250) continue;
                    Assert.Equal((byte)0, scaled[i]);
                    Assert.Equal((byte)0, scaled[i + 1]);
                    // Pbgra32 premultiplied red equals alpha on antialiased edges too.
                    Assert.Equal(scaled[i + 3], scaled[i + 2]);
                    opaque++;
                }
                Assert.True(opaque > 0, $"{property.Name} should tint at high DPI");
            }
        });
    }

    [Fact]
    public void LegacyIconMap_ResolvesAllRemovedPngPathsToFrozenVectors()
    {
        WpfTestHost.Run(() =>
        {
            Assert.Equal(52, LegacyIconMap.LegacyPaths.Count);
            foreach (string path in LegacyIconMap.LegacyPaths)
            {
                Assert.True(LegacyIconMap.TryResolve(path, out var icon), path);
                var drawing = Assert.IsType<DrawingImage>(icon);
                Assert.True(drawing.IsFrozen);

                string packPath = "pack://application:,,,/Shortpad;component" + path.ToUpperInvariant();
                Assert.True(LegacyIconMap.TryResolve(packPath, out var packIcon), packPath);
                Assert.Same(drawing, packIcon);

                string backslashPath = path.Replace('/', '\\');
                Assert.True(LegacyIconMap.TryResolve(backslashPath, out var slashIcon), backslashPath);
                Assert.Same(drawing, slashIcon);
            }

            Assert.False(LegacyIconMap.TryResolve("/Resources/Images/Actions/not-an-icon.png", out _));
            Assert.False(LegacyIconMap.TryResolve(null, out _));
            Assert.False(LegacyIconMap.TryResolve("   ", out _));
        });
    }

    [Fact]
    public void PanelPins_ResolveToFrozenCustomVectors()
    {
        WpfTestHost.Run(() =>
        {
            Assert.True(LegacyIconMap.TryResolve("/Resources/Images/Buttons/button_pin_to_desktop.png", out var pin));
            Assert.True(LegacyIconMap.TryResolve("/Resources/Images/Buttons/button_unpin_from_desktop.png", out var unpin));
            Assert.Same(PanelPinIcons.Pin, pin);
            Assert.Same(PanelPinIcons.Unpin, unpin);
            Assert.True(PanelPinIcons.Pin.IsFrozen);
            Assert.True(PanelPinIcons.Unpin.IsFrozen);
        });
    }

    [Fact]
    public void ActionDefaults_RoundTripWithoutIdentifyingUserBitmaps()
    {
        WpfTestHost.Run(() =>
        {
            foreach (var source in new[] { LucideIcons.FilePlay, LucideIcons.Link, LucideIcons.Puzzle, LucideIcons.SquareTerminal, LucideIcons.Files, LucideIcons.Workflow })
            {
                Assert.True(IsLucideIconConverter.IsBuiltIn(source));
                Assert.True((bool)new IsLucideIconConverter().Convert(source, typeof(bool), null!, System.Globalization.CultureInfo.InvariantCulture));
                Assert.True(LegacyIconMap.TryGetActionDefaultPath(source, out string path));
                Assert.True(LegacyIconMap.TryResolve(path, out var restored));
                Assert.Same(source, restored);
            }
            var bitmap = new BitmapImage();
            Assert.False(IsLucideIconConverter.IsBuiltIn(new System.Windows.Media.DrawingImage()));
            Assert.False(IsLucideIconConverter.IsBuiltIn(null));
            Assert.False((bool)new IsLucideIconConverter().Convert(bitmap, typeof(bool), null!, System.Globalization.CultureInfo.InvariantCulture));
            Assert.False(LegacyIconMap.TryGetActionDefaultPath(bitmap, out _));
        });
    }

    [Fact]
    public void ButtonManagerLoadIconSource_ResolvesLegacyPngPathWithoutThePng()
    {
        WpfTestHost.Run(() =>
        {
            var icon = ButtonManager.LoadIconSource("/Resources/Images/Actions/action_run.png", 24);
            Assert.Same(LucideIcons.FilePlay, icon);

            var legacyScene = SceneIconHelper.ResolveSceneImageSource(new SceneData
            {
                SceneIconPath = "/Resources/Images/Scenes/scene_global.png",
                SceneName = "全局",
                SceneTag = "_global"
            });
            Assert.Same(LucideIcons.Grid3x3, legacyScene);
        });
    }

    private static int CountVisible(byte[] pixels)
    {
        int visible = 0;
        for (int i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] >= 128) visible++;
        }
        return visible;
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
