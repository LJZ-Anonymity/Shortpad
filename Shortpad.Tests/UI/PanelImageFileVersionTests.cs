using System.IO;
using System.Reflection;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Shortpad.Helpers.UI;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests.UI;

public sealed class PanelImageFileVersionTests
{
    [Fact]
    public void BackgroundRefresh_ReusesImageUntilTheFileChanges()
    {
        WpfTestHost.Run(() =>
        {
            string path = Path.Combine(Path.GetTempPath(), $"shortpad-background-{Guid.NewGuid():N}.png");
            var window = new MainWindow();
            void WriteImage(int size)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null)));
                using var file = File.Create(path);
                encoder.Save(file);
            }
            try
            {
                var apply = typeof(MainWindow).GetMethod("ApplyPanelBackground", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var image = (Image)window.FindName("BackgroundImage");
                WriteImage(2);
                apply.Invoke(window, [path]);
                var original = Assert.IsAssignableFrom<BitmapSource>(image.Source);
                apply.Invoke(window, [path]);
                Assert.Same(original, image.Source);
                WriteImage(3);
                apply.Invoke(window, [path]);
                Assert.Equal(3, Assert.IsAssignableFrom<BitmapSource>(image.Source).PixelWidth);
            }
            finally
            {
                window.ShutdownResources();
                window.Close();
                if (File.Exists(path)) File.Delete(path);
            }
        });
    }

    [Fact]
    public void VersionChangesWhenFileIsReplacedOrRemoved()
    {
        string path = Path.Combine(Path.GetTempPath(), $"shortpad-background-{Guid.NewGuid():N}.png");
        try
        {
            var missing = PanelImageFileVersion.Read(path);
            File.WriteAllText(path, "first");
            var first = PanelImageFileVersion.Read(path);
            Assert.NotEqual(missing, first);
            Assert.Equal(first, PanelImageFileVersion.Read(path));
            File.WriteAllText(path, "replacement");
            Assert.NotEqual(first, PanelImageFileVersion.Read(path));
            File.Delete(path);
            Assert.Equal(missing, PanelImageFileVersion.Read(path));
            Assert.Equal(PanelImageFileVersion.Read(null), PanelImageFileVersion.Read(""));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
