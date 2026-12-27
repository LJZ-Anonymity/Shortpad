using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shortpad.Helpers.UI;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class IconThumbnailLoaderTests
{
    [Theory]
    [InlineData(1024, 512, 96, 48)]
    [InlineData(512, 1024, 48, 96)]
    [InlineData(32, 16, 32, 16)]
    public void StaticImages_AreDecodedAtThumbnailSizeAndReleaseTheFile(int width, int height, int expectedWidth, int expectedHeight)
    {
        WpfTestHost.Run(() =>
        {
            string path = Path.Combine(Path.GetTempPath(), $"shortpad-thumbnail-{Guid.NewGuid():N}.png");
            try
            {
                var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var output = File.Create(path)) encoder.Save(output);
                var thumbnail = Assert.IsType<BitmapImage>(IconThumbnailLoader.Load(path));
                Assert.True(thumbnail.IsFrozen);
                Assert.Equal(expectedWidth, thumbnail.PixelWidth);
                Assert.Equal(expectedHeight, thumbnail.PixelHeight);
                using var exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        });
    }

    [Fact]
    public void MissingImage_ReturnsNull() => Assert.Null(IconThumbnailLoader.Load(Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.png")));

    [Fact]
    public void InvalidImage_ReturnsNull()
    {
        WpfTestHost.Run(() =>
        {
            string path = Path.Combine(Path.GetTempPath(), $"shortpad-invalid-{Guid.NewGuid():N}.png");
            try
            {
                File.WriteAllText(path, "not an image");
                Assert.Null(IconThumbnailLoader.Load(path));
            }
            finally { File.Delete(path); }
        });
    }
}
