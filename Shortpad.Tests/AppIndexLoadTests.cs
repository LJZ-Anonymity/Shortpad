using Shortpad.Managers.Platform;
using System.Diagnostics;
using Xunit;
using Xunit.Abstractions;
using Shortpad.Managers;
using Shortpad.Mcp.Tools;
using Shortpad.Services.Mcp;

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

    [Fact]
    public async Task StoreApplicationsExposeIdsAndLoadLogosOnDemand()
    {
        var source = ExecutableApplicationSources.Store;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.ReadAsync(new CancellationToken(true)));
        IReadOnlyList<Shortpad.Platform.Applications.StoreApplication> apps;
        try { apps = await source.ReadAsync(default); }
        catch (UnauthorizedAccessException)
        {
            output.WriteLine("Store enumeration unavailable in this environment.");
            return;
        }
        Assert.All(apps, app =>
        {
            Assert.False(string.IsNullOrWhiteSpace(app.Name));
            Assert.False(string.IsNullOrWhiteSpace(app.Id));
        });
        int readable = 0;
        foreach (var app in apps.Take(3))
        {
            using var logo = await app.OpenLogoAsync();
            if (logo is null) continue;
            Assert.True(logo.CanRead && logo.Length > 0);
            readable++;
        }
        output.WriteLine($"Store applications: {apps.Count}; readable sampled logos: {readable}");
    }

    [Fact]
    public async Task StartMenuExecutableShortcutsAreIndexed()
    {
        var shortcuts = ExecutableApplicationSources.Current.ReadStartMenu().ToArray();
        var apps = await new AppManager().LoadAllApplicationsAsync();
        foreach (var shortcut in shortcuts)
            Assert.Contains(apps, app => string.Equals(app.Name, shortcut.Name, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(app.Location, shortcut.Location, StringComparison.OrdinalIgnoreCase));
        output.WriteLine($"Executable shortcuts indexed: {shortcuts.Length}");

        // 可选的本机只读探测，使用与 MCP 搜索相同的入口。
        string? query = Environment.GetEnvironmentVariable("SHORTPAD_TEST_APPLICATION_QUERY");
        if (!string.IsNullOrWhiteSpace(query))
        {
            var external = new McpExternalSearchSession(() => true, _ => true,
                McpWindowsTargets.List, McpWindowsTargets.Read, (_, _) => true,
                (_, _) => throw new InvalidOperationException("Search must not dispatch."),
                searchRead: McpWindowsTargets.ReadForSearch);
            var tools = new ShortpadSearchTools(new McpActionService(external: external));
            var watch = Stopwatch.StartNew();
            var result = await tools.Search("# " + query);
            watch.Stop();
            double firstMs = watch.Elapsed.TotalMilliseconds;
            Assert.Contains(result.Items, item => string.Equals(item.Name, query, StringComparison.OrdinalIgnoreCase));
            Assert.True(result.Items.Single(item => string.Equals(item.Name, query, StringComparison.OrdinalIgnoreCase)).Executable);
            watch.Restart();
            for (int i = 0; i < 10; i++) await tools.Search("# " + query);
            watch.Stop();
            double warmMs = watch.Elapsed.TotalMilliseconds / 10;
            var listed = Assert.Single(McpWindowsTargets.List(McpExternalKind.Application, default)
                .Where(item => string.Equals(item.Name, query, StringComparison.OrdinalIgnoreCase)));
            watch.Restart();
            var verified = McpWindowsTargets.Read(McpExternalKind.Application, listed.Key);
            watch.Stop();
            Assert.NotNull(verified);
            Assert.NotEqual(listed.Identity, verified!.Identity);
            output.WriteLine($"MCP application query found: {query}; first={firstMs:F1}ms warm mean={warmMs:F1}ms fresh verification={watch.Elapsed.TotalMilliseconds:F1}ms");
        }
    }
}
