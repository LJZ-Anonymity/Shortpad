using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shortpad.Managers;
using Xunit;

namespace Shortpad.Tests.UI;

public sealed class TrayIconCacheTests
{
    [Fact]
    public void TrayIcons_ReuseUnchangedFilesAndReloadReplacements()
    {
        WpfTestHost.Run(() =>
        {
            string path = Path.Combine(Path.GetTempPath(), $"shortpad-tray-{Guid.NewGuid():N}.png");
            void WriteImage(int size)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null)));
                using var file = File.Create(path);
                encoder.Save(file);
            }
            try
            {
                WriteImage(2);
                var running = AppStateManager.GetTrayIcon(path, pause: false);
                Assert.NotNull(running);
                Assert.True(running.IsFrozen);
                Assert.Same(running, AppStateManager.GetTrayIcon(path, pause: false));
                var paused = AppStateManager.GetTrayIcon(pausedPath: path, pause: true);
                Assert.Same(paused, AppStateManager.GetTrayIcon(pausedPath: path, pause: true));
                WriteImage(3);
                Assert.Equal(3, AppStateManager.GetTrayIcon(path, pause: false).PixelWidth);
                File.Delete(path);
                Assert.Null(AppStateManager.GetTrayIcon(path, pause: false));
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        });
    }
}
