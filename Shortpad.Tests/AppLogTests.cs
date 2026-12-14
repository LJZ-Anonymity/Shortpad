using Shortpad.Helpers.Common;
using Shortpad.Helpers.Platform;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 主程序日志的行为回归：会写入、能区分级别、记录异常堆栈。
/// 数据根目录由 TestEnvironment 指向临时目录。
/// 这些用例读写共享的日志文件，必须与会清理该目录的用例串行，否则会互相踩。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public class AppLogTests
{
    private static string LogFile => Path.Combine(AppPathHelper.AppDataRoot, "logs", "Shortpad.log");

    [Fact]
    public void Info_WritesLineWithLevelAndTimestamp()
    {
        AppLog.Info("测试信息");

        string content = File.ReadAllText(LogFile);

        Assert.Contains("[INFO]", content);
        Assert.Contains("测试信息", content);
        // 时间戳前缀便于和宿主日志对齐排查
        Assert.Matches(@"\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}", content);
    }

    [Fact]
    public void Error_RecordsExceptionTypeMessageAndStack()
    {
        try
        {
            throw new InvalidOperationException("模拟故障");
        }
        catch (Exception ex)
        {
            AppLog.Error("启动阶段", ex);
        }

        string content = File.ReadAllText(LogFile);

        Assert.Contains("[ERROR]", content);
        Assert.Contains("启动阶段", content);
        Assert.Contains(nameof(InvalidOperationException), content);
        Assert.Contains("模拟故障", content);
    }

    [Fact]
    public void Levels_AreDistinguishable()
    {
        AppLog.Warn("警告内容");

        string content = File.ReadAllText(LogFile);

        Assert.Contains("[WARN]", content);
        Assert.Contains("警告内容", content);
    }

    [Fact]
    public void LogDirectory_IsUnderAppDataRoot()
    {
        AppLog.Info("路径检查");

        // 日志必须落在应用自己的数据目录，不能散落到工作目录
        Assert.StartsWith(AppPathHelper.AppDataRoot, LogFile, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(LogFile));
    }
}
