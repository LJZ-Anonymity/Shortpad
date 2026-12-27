using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Shortpad.Helpers.Platform;
using Shortpad.Models;
using Shortpad.Services.Search;
using Shortpad.Windows.MainWindows;
using Xunit;

namespace Shortpad.Tests.UI;

[Collection(WpfCollection.Name)]
public sealed class ApplicationIconTests
{
    [Fact]
    public void SvgRenderingRemainsUsableAfterNativeBitmapRelease()
    {
        WpfTestHost.Run(() =>
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid() + ".svg");
            try
            {
                System.IO.File.WriteAllText(path, """<svg xmlns="http://www.w3.org/2000/svg" width="16" height="16"><rect width="16" height="16" fill="red"/></svg>""");
                var image = Shortpad.Managers.IconManager.LoadSvgToBitmapImage(path);
                Assert.Equal(16, image.PixelWidth);
                Assert.Equal(16, image.PixelHeight);
                var converted = new System.Windows.Media.Imaging.FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
                var pixels = new byte[16 * 16 * 4];
                converted.CopyPixels(pixels, 16 * 4, 0);
                Assert.True(pixels[2] > 200 && pixels[3] > 200);
            }
            finally { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
        });
    }

    [Fact]
    public void ExtractsFrozenIconFromBuiltApplication()
    {
        WpfTestHost.Run(() =>
        {
            string path = System.IO.Path.Combine(AppContext.BaseDirectory, "Shortpad.exe");
            Assert.True(System.IO.File.Exists(path), path);
            var image = Assert.IsAssignableFrom<System.Windows.Media.Imaging.BitmapSource>(
                ApplicationIconExtractor.Extract(path));
            Assert.True(image.IsFrozen);
            Assert.Equal(64, image.PixelWidth);
            Assert.Null(ApplicationIconExtractor.Extract(path, 0));
            Assert.Null(ApplicationIconExtractor.Extract(path + ".missing"));
        });
    }

    [Fact]
    public void SearchRowUpdatesWhenDeferredIconArrives()
    {
        WpfTestHost.Run(() =>
        {
            var frame = new DispatcherFrame();
            Exception? failure = null;
            async void Run()
            {
                var completion = new TaskCompletionSource<ImageSource>(TaskCreationOptions.RunContinuationsAsynchronously);
                var info = new AppInfo { Name = "IconProbe", Location = "fake", IconLoader = () => completion.Task };
                var service = new WindowsSearchService((_, _) => [],
                    () => [new("IconProbe", "fake", false, Info: info)]);
                var window = new SearchWindow((_, _) => [], null, null, null, false, service)
                    { Opacity = 0, ShowActivated = false, ShowInTaskbar = false };
                try
                {
                    window.Show();
                    ((TextBox)window.FindName("SearchBox")).Text = "#IconProbe";
                    var panel = (StackPanel)window.FindName("stackPanel");
                    async Task Until(Func<bool> condition)
                    {
                        var deadline = DateTime.UtcNow.AddSeconds(10);
                        while (!condition())
                        {
                            if (DateTime.UtcNow > deadline) throw new TimeoutException();
                            await Task.Delay(10);
                        }
                    }
                    await Until(() => panel.Children.OfType<Button>().Any(b => b.Tag is ApplicationSearchTarget));
                    var row = panel.Children.OfType<Button>().Single(b => b.Tag is ApplicationSearchTarget);
                    var image = ((Grid)row.Content).Children.OfType<Image>().Single();
                    var fallback = image.Source;
                    var loaded = new DrawingImage(new GeometryDrawing(Brushes.Red, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
                    loaded.Freeze();
                    completion.SetResult(loaded);
                    await Until(() => ReferenceEquals(image.Source, loaded));
                    Assert.NotSame(fallback, image.Source);
                }
                catch (Exception ex) { failure = ex; }
                finally { window.Close(); frame.Continue = false; }
            }
            Dispatcher.CurrentDispatcher.BeginInvoke((Action)Run);
            Dispatcher.PushFrame(frame);
            if (failure != null) throw new Exception("Deferred icon regression", failure);
        });
    }
}
