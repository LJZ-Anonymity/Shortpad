using System.IO;
using System.Windows.Media.Imaging;

namespace Shortpad.Helpers.UI;

internal static class IconThumbnailLoader
{
    // The picker displays 40-DIP icons. Leave room for high-DPI displays.
    internal const int MaxPixelSize = 96;

    internal static BitmapImage? Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
            var frame = decoder.Frames[0];
            int width = frame.PixelWidth, height = frame.PixelHeight;
            if (width <= 0 || height <= 0) return null;
            stream.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            if (Math.Max(width, height) > MaxPixelSize)
            {
                if (width >= height) image.DecodePixelWidth = MaxPixelSize;
                else image.DecodePixelHeight = MaxPixelSize;
            }
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or FileFormatException or UnauthorizedAccessException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
