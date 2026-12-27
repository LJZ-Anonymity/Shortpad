using System.IO;
using System.Windows.Media.Imaging;

namespace Shortpad.Plugins.Marketplace;

internal static class PluginIconDecoder
{
    internal static BitmapSource Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        if (bytes.Length >= 6 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 1 && bytes[3] == 0)
        {
            // BitmapImage uses the first ICO frame, often 16px. Select a native
            // frame before saving so small frames are never enlarged.
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames.OrderByDescending(f => (long)f.PixelWidth * f.PixelHeight)
                .ThenByDescending(f => f.Format.BitsPerPixel).FirstOrDefault()
                ?? throw new InvalidDataException("图标没有可用帧。");
            frame.Freeze();
            return frame;
        }

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.DecodePixelWidth = 256;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}
