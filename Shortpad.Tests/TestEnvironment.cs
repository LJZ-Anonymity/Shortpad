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
        string root = Path.Combine(Path.GetTempPath(), "shortpad-tests-root");
        Directory.CreateDirectory(root);

        string configPath = Path.Combine(AppContext.BaseDirectory, "settings.ini");
        File.WriteAllLines(configPath, new[]
        {
            "# 由测试自动生成：应用数据根目录指向临时目录",
            string.Concat("path=", root)
        });
    }
}
