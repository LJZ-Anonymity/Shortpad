using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shortpad.Helpers.Platform;

internal static class ApplicationIconExtractor
{
    // Request a larger source for scaled displays. The shell selects the closest
    // available image in the icon group.
    internal const int DefaultSize = 64;

    internal static ImageSource? Extract(string path, int size = DefaultSize)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || size is < 1 or > 256)
            return null;

        IntPtr handle = IntPtr.Zero;
        try
        {
            if (SHDefExtractIcon(path, 0, 0, out handle, IntPtr.Zero, (uint)size) != 0 ||
                handle == IntPtr.Zero)
                return null;

            var image = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (handle != IntPtr.Zero) DestroyIcon(handle);
        }
    }

    [DllImport("shell32.dll", EntryPoint = "SHDefExtractIconW", CharSet = CharSet.Unicode)]
    private static extern int SHDefExtractIcon(string file, int index, uint flags,
        out IntPtr large, IntPtr small, uint size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
