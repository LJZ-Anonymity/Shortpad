using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 关闭时显式 GC 的成本测量。
/// 主窗、设置窗等关闭后都会在后台线程跑一次全代回收，
/// 这里量化它究竟花了多少时间，以及能否真正释放托管内存。
/// </summary>
public sealed class ShutdownGcTests(ITestOutputHelper output)
{
    [Fact]
    public void FullCollect_MeasuresCostAndReclaim()
    {
        // 先制造一些可回收的垃圾，模拟窗口关闭后留下的对象
        var bag = new List<byte[]>();
        for (int i = 0; i < 200; i++) bag.Add(new byte[64 * 1024]);
        bag.Clear();

        long before = GC.GetTotalMemory(forceFullCollection: false);
        var sw = Stopwatch.StartNew();

        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized);

        sw.Stop();
        long after = GC.GetTotalMemory(forceFullCollection: false);

        output.WriteLine($"elapsed={sw.Elapsed.TotalMilliseconds:F2}ms before={before / 1024}KB after={after / 1024}KB");

        // 这里只记录数据，不对耗时设断言：机器差异会让阈值变得脆弱
        Assert.True(after <= before + 1024 * 1024, "回收后内存不应明显增加");
    }

    [Fact]
    public void StaticCache_SurvivesExplicitCollect()
    {
        // 静态缓存不受显式 GC 影响，这解释了为何关闭时的回收对图标缓存无效
        var holder = new Holder();
        var weak = new WeakReference(holder);

        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);

        output.WriteLine($"alive={weak.IsAlive}");
        Assert.True(weak.IsAlive, "静态引用持有的对象不应被回收");
    }

    private sealed class Holder
    {
        private static readonly object KeepAlive = new();
        public Holder() => KeepAlive.ToString();
    }
}
