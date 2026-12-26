using System.Windows.Media.Imaging;
using System.Windows.Media;
using Shortpad.Helpers.UI;
using System.Windows;
using Xunit;

namespace Shortpad.Tests.UI;

public sealed class PanelBackgroundTests
{
    [Fact]
    public void TitleStrip_UsesAdjacentImageWithoutStretchingOutsideBounds()
    {
        var image = new Rect(0, 0, 400, 400);
        Assert.Equal(new Rect(.1, 49d / 400, .8, 31d / 400),
            PanelBackgroundMapping.TitleViewbox(image, new Rect(40, 80, 320, 240), 31));
        Assert.Equal(new Rect(.1, 0, .8, 31d / 400),
            PanelBackgroundMapping.TitleViewbox(image, new Rect(40, 0, 320, 240), 31));
        Assert.Null(PanelBackgroundMapping.TitleViewbox(image, new Rect(-10, 0, 320, 240), 31));
    }

    [Fact]
    public void SlotAndPageMapping_UsesImageCoordinatesAndRejectsInvalidSlots()
    {
        var image = new Rect(0, 0, 400, 400);
        var region = new Rect(40, 80, 320, 240);
        Assert.Equal(new Rect(.125, .225, .15, .15),
            PanelBackgroundMapping.Viewbox(image, region, 3, 0, 60, false));
        Assert.Equal(new Rect(.1, .2, .8, .6),
            PanelBackgroundMapping.Viewbox(image, region, 3, 0, 60, true));
        Assert.True(PanelBackgroundMapping.TrySlot(123, 3, 2, out int index));
        Assert.Equal(6, index);
        Assert.False(PanelBackgroundMapping.TrySlot(141, 3, 2, out _));
        Assert.False(PanelBackgroundMapping.TrySlot(211, 3, 2, out _));
        Assert.Null(PanelBackgroundMapping.Viewbox(image, region, 3, 12, 60, false));
        Assert.Null(PanelBackgroundMapping.Viewbox(image, Rect.Empty, 3, 0, 60, true));
    }

    [Fact]
    public void Layers_RenderTheCorrespondingSourcePixels()
    {
        WpfTestHost.Run(() =>
        {
            var source = BitmapSource.Create(4, 1, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 0, 255, 255, 255 }, 16);
            var region = new PanelRegion("common", 1, 1, new Rect(0, 0, 400, 100));
            try
            {
                PanelBackground.Current.Publish(new(source, 1, new Rect(0, 0, 400, 100), 100, region, region with { Table = "_global" }));
                byte[] Pixel(int id)
                {
                    var layer = new PanelImageLayer { Table = "common", Id = id };
                    RenderOptions.SetBitmapScalingMode(layer, BitmapScalingMode.NearestNeighbor);
                    layer.Measure(new Size(100, 100));
                    layer.Arrange(new Rect(0, 0, 100, 100));
                    var bitmap = new RenderTargetBitmap(100, 100, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(layer);
                    var pixel = new byte[4];
                    bitmap.CopyPixels(new Int32Rect(50, 50, 1, 1), pixel, 4, 0);
                    return pixel;
                }
                Assert.Equal(new byte[] { 0, 0, 255, 255 }, Pixel(11));
                Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(12));
                Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(13));
            }
            finally { PanelBackground.Current.Publish(null); }
        });
    }

    [Fact]
    public void Brushes_ShareSourceAndFollowReplacementAndFallback()
    {
        WpfTestHost.Run(() =>
        {
            var source = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, 8);
            var region = new PanelRegion("common", 4, 2, new Rect(0, 0, 400, 400));
            var global = new PanelRegion("_global", 3, 1, new Rect(0, 0, 400, 300));
            var snapshot = new PanelBackgroundSnapshot(source, .7, new Rect(0, 0, 400, 400), 100, global, region);
            try
            {
                PanelBackground.Current.Publish(snapshot);
                var first = PanelBackground.Current.CreateBrush("common", 11, false)!;
                var second = PanelBackground.Current.CreateBrush("common", 14, false)!;
                Assert.Same(source, first.ImageSource);
                Assert.Same(source, second.ImageSource);
                Assert.NotSame(first, second);
                Assert.Equal(.7, first.Opacity);
                Assert.Equal(first.Viewbox.Right, second.Viewbox.Left - .5, 8);
                Assert.Null(PanelBackground.Current.CreateBrush("other", 11, false));
                Assert.Null(PanelBackground.Current.CreateBrush("common", 211, false));
                PanelBackground.Current.Publish(snapshot with { Opacity = 0 });
                Assert.Null(PanelBackground.Current.CreateBrush("common", 0, true));
                PanelBackground.Current.Publish(null);
                Assert.Null(PanelBackground.Current.CreateBrush("common", 11, false));
            }
            finally { PanelBackground.Current.Publish(null); }
        });
    }
}
