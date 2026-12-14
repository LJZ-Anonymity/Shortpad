using Shortpad.Managers.Platform;
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 应用索引缓存的回归测试。
/// 枚举注册表与 UWP 包并解析图标约需十余秒，
/// 缓存必须让第二次加载变成近乎瞬时，同时“刷新”能强制重建。
/// </summary>
public sealed class AppIndexCacheTests
{
    private readonly ITestOutputHelper _output;

    public AppIndexCacheTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void SecondLoad_IsServedFromCache()
    {
        // 先清掉可能由其他用例填充的缓存，确保从冷状态开始
        new AppManager().ClearCache();

        var first = new AppManager();
        var sw1 = Stopwatch.StartNew();
        var apps1 = first.LoadAllApplicationsAsync().GetAwaiter().GetResult();
        sw1.Stop();

        // 新建实例模拟再次打开窗口：缓存是静态的，应直接命中
        var second = new AppManager();
        var sw2 = Stopwatch.StartNew();
        var apps2 = second.LoadAllApplicationsAsync().GetAwaiter().GetResult();
        sw2.Stop();

        _output.WriteLine($"first={sw1.Elapsed.TotalMilliseconds:F0}ms second={sw2.Elapsed.TotalMilliseconds:F0}ms count={apps2.Count}");

        Assert.Equal(apps1.Count, apps2.Count);
        // 缓存命中应是数量级的差距；1600ms 之类的小差异不具判断力，故要求严格小于首次的 1/5
        Assert.True(sw2.Elapsed.TotalMilliseconds < sw1.Elapsed.TotalMilliseconds / 5 + 5,
            $"第二次加载未命中缓存：{sw2.Elapsed.TotalMilliseconds:F0}ms vs {sw1.Elapsed.TotalMilliseconds:F0}ms");
    }

    [Fact]
    public void ReturnedList_IsIndependentCopy()
    {
        var manager = new AppManager();
        var first = manager.LoadAllApplicationsAsync().GetAwaiter().GetResult();
        int original = first.Count;

        // 调用方改动返回的列表，不应污染缓存
        first.Clear();
        var second = manager.LoadAllApplicationsAsync().GetAwaiter().GetResult();

        Assert.Equal(original, second.Count);
    }

    [Fact]
    public void ClearCache_ForcesRebuild()
    {
        var manager = new AppManager();
        var first = manager.LoadAllApplicationsAsync().GetAwaiter().GetResult();
        int original = first.Count;

        manager.ClearCache();

        // 刷新按钮走这条路径，清缓存后应重新枚举并得到同样数量的结果
        var rebuilt = new AppManager().LoadAllApplicationsAsync().GetAwaiter().GetResult();
        Assert.Equal(original, rebuilt.Count);
    }
}
