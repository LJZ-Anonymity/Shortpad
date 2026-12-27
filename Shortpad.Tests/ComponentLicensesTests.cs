using System.IO;
using System.Windows;
using Xunit;

namespace Shortpad.Tests;

[Collection(WpfCollection.Name)]
public sealed class ComponentLicensesTests
{
    [Fact]
    public void EmbeddedLicenseResource_ListsCurrentRuntimeComponents()
    {
        WpfTestHost.Run(() =>
        {
            var resource = Application.GetResourceStream(
                new Uri("/Shortpad;component/ComponentLicenses.txt", UriKind.Relative));
            Assert.NotNull(resource);

            using var reader = new StreamReader(resource!.Stream);
            string content = reader.ReadToEnd();

            Assert.Contains("Hardcodet.NotifyIcon.Wpf", content);
            Assert.Contains("Magick.NET-Q8-AnyCPU", content);
            Assert.Contains("SharpHook", content);
            Assert.Contains("SQLitePCLRawEx.bundle_e_sqlite3", content);
            Assert.Contains("Svg", content);
            Assert.Contains("System.Data.SQLite", content);
            Assert.Contains("WpfAnimatedGif", content);
            Assert.Contains("ModelContextProtocol.AspNetCore", content);
            Assert.Contains("Microsoft.Extensions.AI.Abstractions", content);
            Assert.DoesNotContain("HandyControl", content);
            Assert.DoesNotContain("Newtonsoft.Json", content);
            Assert.DoesNotContain("Microsoft.Xaml.Behaviors.Wpf", content);
        });
    }
}
