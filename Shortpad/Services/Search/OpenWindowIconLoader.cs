using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shortpad.Helpers.Platform;

namespace Shortpad.Services.Search;

internal static class OpenWindowIconLoader
{
    private static readonly SemaphoreSlim Slots = new(4, 4);
    private const uint GetIcon = 0x007F;
    private const uint TimeoutFlags = 0x0001 | 0x0002; // SMTO_BLOCK | SMTO_ABORTIFHUNG

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SendMessageTimeout(nint hwnd, uint message, nuint wParam, nint lParam,
        uint flags, uint timeout, out nuint result);
    [DllImport("user32.dll")] private static extern nint GetClassLongPtrW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern uint GetClassLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern nint CopyIcon(nint icon);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyIcon(nint icon);

    internal static async Task<ImageSource?> LoadAsync(OpenWindowTarget target, CancellationToken token)
    {
        await Slots.WaitAsync(token).ConfigureAwait(false);
        try { return await Task.Run(() => Load(target), token).ConfigureAwait(false); }
        finally { Slots.Release(); }
    }

    internal static ImageSource? Load(OpenWindowTarget target)
    {
        if (target.Handle == 0 || target.ProcessId == 0 ||
            GetWindowThreadProcessId(target.Handle, out uint pid) == 0 || pid != target.ProcessId) return null;

        // The window owns the returned handles. Copy before converting and destroy only the copy.
        nint owned = 0;
        try
        {
            foreach (nuint size in new nuint[] { 2, 0, 1 })
            {
                if (SendMessageTimeout(target.Handle, GetIcon, size, 0, TimeoutFlags, 75, out nuint icon) != 0 && icon != 0)
                    owned = CopyIcon((nint)icon);
                if (owned != 0) break;
            }
            if (owned == 0)
            {
                foreach (int index in new[] { -34, -14 })
                {
                    nint icon = IntPtr.Size == 8 ? GetClassLongPtrW(target.Handle, index) : (nint)GetClassLongW(target.Handle, index);
                    if (icon != 0) owned = CopyIcon(icon);
                    if (owned != 0) break;
                }
            }
            if (GetWindowThreadProcessId(target.Handle, out pid) == 0 || pid != target.ProcessId) return null;
            if (owned != 0)
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(owned, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            // Some applications provide only an executable icon.
            using var process = Process.GetProcessById((int)pid);
            string? path = process.MainModule?.FileName;
            return path == null ? null : ApplicationIconExtractor.Extract(path);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception
            or System.IO.IOException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException) { return null; }
        finally { if (owned != 0) DestroyIcon(owned); }
    }
}
