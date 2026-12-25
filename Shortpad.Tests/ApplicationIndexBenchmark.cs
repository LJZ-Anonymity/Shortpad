using System.Diagnostics;
using System.IO;
using Shortpad.Managers.Platform;
using Shortpad.Models;
using Xunit;

namespace Shortpad.Tests;

internal sealed class ApplicationIndexBenchmarkFactAttribute : FactAttribute
{
    public ApplicationIndexBenchmarkFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("SHORTPAD_APP_INDEX_BENCHMARK") != "1")
            Skip = "Opt-in benchmark reads installed application metadata.";
    }
}

public sealed class ApplicationIndexBenchmark
{
    [ApplicationIndexBenchmarkFact]
    public async Task MeasureInstalledApplicationIndex()
    {
        Assert.StartsWith(Path.GetTempPath(), Shortpad.Helpers.Platform.AppPathHelper.AppDataRoot, StringComparison.OrdinalIgnoreCase);
        var manager = new AppManager();
        var cold = new List<double>();
        var hot = new List<double>();
        using var process = Process.GetCurrentProcess();
        long before = process.WorkingSet64;
        List<AppInfo> apps = [];
        for (int i = 0; i < 5; i++)
        {
            manager.ClearCache();
            var watch = Stopwatch.StartNew();
            apps = await Task.Run(() => manager.LoadAllApplicationsAsync());
            cold.Add(watch.Elapsed.TotalMilliseconds);
        }
        for (int i = 0; i < 30; i++)
        {
            var watch = Stopwatch.StartNew();
            await manager.LoadAllApplicationsAsync();
            hot.Add(watch.Elapsed.TotalMilliseconds);
        }
        var iconTimes = new System.Collections.Concurrent.ConcurrentBag<double>();
        var pending = new List<Task>();
        WpfTestHost.Run(() =>
        {
            foreach (var app in apps.Take(12))
            {
                var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var watch = Stopwatch.StartNew();
                app.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName != nameof(AppInfo.Icon)) return;
                    iconTimes.Add(watch.Elapsed.TotalMilliseconds);
                    completion.TrySetResult();
                };
                _ = app.Icon;
                pending.Add(completion.Task);
            }
        });
        await Task.WhenAny(Task.WhenAll(pending), Task.Delay(TimeSpan.FromSeconds(10)));
        process.Refresh();
        static string Stats(List<double> samples)
        {
            if (samples.Count == 0) return "no samples";
            samples.Sort();
            double P(double p) => samples[Math.Max(0, (int)Math.Ceiling(samples.Count * p) - 1)];
            return $"n={samples.Count}, p50={P(.5):F1}ms, p95={P(.95):F1}ms";
        }
        string report = $"apps={apps.Count}\ncold: {Stats(cold)}\nhot: {Stats(hot)}\n" +
            $"icons: {Stats(iconTimes.ToList())}, requested={pending.Count}\n" +
            $"working set before={before / 1048576}MiB after={process.WorkingSet64 / 1048576}MiB\n";
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "shortpad-app-index-benchmark.txt"), report);
        Assert.True(apps.Count > 0, "Installed application enumeration returned no entries.");
    }
}
