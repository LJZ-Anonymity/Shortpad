using Shortpad.Managers.Platform;
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;

namespace Shortpad.Tests;

/// <summary>
/// 应用索引加载的耗时测量。
/// FindAppsWindow 每次打开都会新建 AppManager 并重新枚举注册表与 UWP 包，
/// 这里量化单次加载成本，作为是否需要结果缓存的依据。
/// </summary>
public sealed class AppIndexLoadTests(ITestOutputHelper output)
{
    [Fact]
    public void LoadAllApplications_ReportsDurationAndCount()
    {
        var manager = new AppManager();
        var sw = Stopwatch.StartNew();
        var apps = manager.LoadAllApplicationsAsync().GetAwaiter().GetResult();
        sw.Stop();

        output.WriteLine($"elapsed={sw.Elapsed.TotalMilliseconds:F0}ms apps={apps.Count}");

        // 只记录数据，不对绝对耗时设断言：机器与已装应用数量差异很大
        Assert.NotNull(apps);
    }

    [Fact]
    public void LoadAllApplications_HasNoDuplicateEntries()
    {
        var manager = new AppManager();
        var apps = manager.LoadAllApplicationsAsync().GetAwaiter().GetResult();

        // 注册表与 UWP 两条来源可能命中同一应用，去重靠 _addedKeys 保证
        var duplicates = apps
            .GroupBy(a => (a.Name, a.Location))
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .Take(3)
            .ToList();

        output.WriteLine($"apps={apps.Count} duplicates={duplicates.Count}");
        Assert.Empty(duplicates);
    }
}
