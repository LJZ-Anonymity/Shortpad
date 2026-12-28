using Shortpad.Helpers.Common;
using System.IO;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 主程序日志的行为回归：会写入、能区分级别、记录异常堆栈。
/// 测试在测试程序集目录的 logs 下运行，日志用例串行执行。
/// </summary>
[Collection(SharedDatabaseCollection.Name)]
public class AppLogTests
{
    private static string LogFile => AppLog.CurrentFilePath;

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
    public void Write_RecreatesMissingLogDirectory()
    {
        // Never move a production log directory if this test is launched from an unexpected location.
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "Shortpad.Tests.dll")));
        string root = Path.GetFullPath(AppContext.BaseDirectory);

        AppLog.Info("before directory removal");
        Assert.True(File.Exists(LogFile));

        string logDirectory = AppLog.DirectoryPath;
        string savedDirectory = Path.Combine(root, $"logs-saved-{Guid.NewGuid():N}");
        string recoveredDirectory = Path.Combine(root, $"logs-recovered-{Guid.NewGuid():N}");
        Directory.Move(logDirectory, savedDirectory);
        try
        {
            Assert.False(Directory.Exists(logDirectory));

            AppLog.Info("after directory removal");

            Assert.Contains("after directory removal", File.ReadAllText(LogFile));
        }
        finally
        {
            if (Directory.Exists(logDirectory))
                Directory.Move(logDirectory, recoveredDirectory);
            Directory.Move(savedDirectory, logDirectory);
        }
    }

    [Fact]
    public void LogDirectory_IsUnderProgramDirectory()
    {
        AppLog.Info("路径检查");

        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "logs", "Shortpad.log"), LogFile);
        Assert.True(File.Exists(LogFile));
    }
}
