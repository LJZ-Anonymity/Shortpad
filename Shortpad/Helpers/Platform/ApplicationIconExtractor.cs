using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shortpad.Platform.Windows;

namespace Shortpad.Helpers.Platform;

internal static class ApplicationIconExtractor
{
    internal const int DefaultSize = 64;

    internal static ImageSource? Extract(string path, int size = DefaultSize)
    {
        using var icon = WindowsApplicationIcons.Extract(path, size);
        if (icon == null || icon.IsInvalid) return null;

        try
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(icon.DangerousGetHandle(), Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
