using Shortpad.Managers;
using System.IO;
using System.Windows.Media.Imaging;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 图标缓存的容量与失效测试。
/// 缓存键含解码宽度，用户调整按钮大小后同一图标会产生新键；
/// 没有上限时旧条目会一直留在内存里，这里确保淘汰真的生效。
/// </summary>
public sealed class IconCacheTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _folder = Path.Combine(
        Path.GetTempPath(), "shortpad-iconcache", Guid.NewGuid().ToString("N"));

    public IconCacheTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_folder);
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch { }
    }

    /// <summary>生成一张最小的 PNG，避免测试依赖资源文件</summary>
    private string CreatePng(string name)
    {
        string path = Path.Combine(_folder, name);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(
            BitmapSource.Create(2, 2, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, new byte[16], 8)));
        using var fs = File.Create(path);
        encoder.Save(fs);
        return path;
    }

    [Fact]
    public void SamePathAndSize_ReusesCachedInstance()
    {
        string path = CreatePng("a.png");

        var first = ButtonManager.LoadIconSource(path, 24);
        var second = ButtonManager.LoadIconSource(path, 24);

        // 同键必须复用，避免每次渲染都重新解码
        Assert.Same(first, second);
    }

    [Fact]
    public void DifferentDisplaySize_ProducesSeparateEntries()
    {
        string path = CreatePng("b.png");

        var small = ButtonManager.LoadIconSource(path, 24);
        var large = ButtonManager.LoadIconSource(path, 48);

        // 尺寸不同则解码宽度不同，必须是两个对象
        Assert.NotSame(small, large);
    }

    [Fact]
    public void Cache_DoesNotGrowWithoutBound()
    {
        // 每个解码宽度都产生一个新键，模拟用户反复调整按钮大小。
        // 数量必须明显超过上限，否则测不到淘汰逻辑。
        string path = CreatePng("c.png");

        // 每个尺寸对应一个键，这里放入远多于上限的条目
        for (int i = 0; i < 1200; i++)
            ButtonManager.LoadIconSource(path, 16 + i * 0.5);

        int after = ButtonManager.IconCacheCount;
        _output.WriteLine($"after={after} limit=512");

        // 上限 512，留出并发插入的余量
        Assert.True(after <= 512 + 64, $"图标缓存无界增长：{after}");
    }
}
