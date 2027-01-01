using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace Shortpad.Platform.Windows;

public static class WindowsApplicationIcons
{
    public sealed class IconHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal IconHandle(nint handle) : base(true) => SetHandle(handle);

        protected override bool ReleaseHandle() => DestroyIcon(handle);
    }

    public static IconHandle? Extract(string path, int size)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || size is < 1 or > 256)
            return null;

        nint raw = 0;
        try
        {
            int result = SHDefExtractIcon(path, 0, 0, out raw, 0, (uint)size);
            if (result != 0 || raw == 0) return null;
            var icon = new IconHandle(raw);
            raw = 0;
            return icon;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            if (raw != 0) DestroyIcon(raw);
        }
    }

    [DllImport("shell32.dll", EntryPoint = "SHDefExtractIconW", CharSet = CharSet.Unicode)]
    private static extern int SHDefExtractIcon(string file, int index, uint flags,
        out nint large, nint small, uint size);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);
}
