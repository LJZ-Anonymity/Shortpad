using System.Reflection;
using System.Windows;
using System.IO;
using System.Runtime.CompilerServices;

namespace Shortpad.Tests;

/// <summary>
/// 在测试程序集加载时把应用数据根目录指向临时目录。
/// AppPathHelper 通过程序目录下的 settings.ini 决定根目录，
/// 这里提前写入，保证测试不会读到、也不会写入用户的真实数据。
/// </summary>
internal static class TestEnvironment
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        bool review = Environment.GetCommandLineArgs().Any(a => a is "--review" or "--review-smoke");
        string root = review
            ? Path.Combine(Path.GetTempPath(), "ShortpadReview", Guid.NewGuid().ToString("N"))
            : Path.Combine(Path.GetTempPath(), "shortpad-tests-root");

        // 每次运行前清空，避免上一次遗留的库影响用例结果
        try
        {
            System.Data.SQLite.SQLiteConnection.ClearAllPools();
            if (!review && Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
        catch
        {
            // 清理失败不应阻断测试，用例内部仍会删除自己创建的库
        }

        Directory.CreateDirectory(root);

        if (review)
        {
            Shortpad.Helpers.Platform.AppPathHelper.SetIsolatedReviewRoot(root);
            ConfigureResourceAssembly();
            return;
        }

        string configPath = Path.Combine(AppContext.BaseDirectory, "settings.ini");
        File.WriteAllLines(configPath, new[]
        {
            "# 由测试自动生成：应用数据根目录指向临时目录",
            string.Concat("path=", root)
        });

        ConfigureResourceAssembly();
    }

    private static void ConfigureResourceAssembly()
    {
        var entryAssembly = Assembly.GetEntryAssembly();
        try
        {
            // 必须早于任何 WPF 资源查找；测试宿主不是图标资源所在的应用程序集。
            Assembly.SetEntryAssembly(null);
            Application.ResourceAssembly = typeof(App).Assembly;
        }
        finally
        {
            Assembly.SetEntryAssembly(entryAssembly);
        }
    }
}
