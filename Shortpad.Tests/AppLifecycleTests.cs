using Shortpad.Managers.Platform;
using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 退出清理与单实例检测的行为回归。
/// 这些接口不依赖 WPF 窗口，可在主机内直接验证。
/// </summary>
public class AppLifecycleTests
{
    [Fact]
    public void CheckForOtherInstances_FirstCallerWins()
    {
        string name = "ShortpadTests_SingleInstance_" + Guid.NewGuid().ToString("N");

        bool first = SingleInstanceManager.CheckForOtherInstances(name, out bool firstIsNew);
        bool second = SingleInstanceManager.CheckForOtherInstances(name, out bool secondIsNew);

        try
        {
            Assert.True(first);
            Assert.True(firstIsNew);
            // 第二个调用方必须被识别为已有实例，否则会创建重复主窗
            Assert.False(second);
            Assert.False(secondIsNew);
        }
        finally
        {
            SingleInstanceManager.ReleaseMutex();
        }
    }

    [Fact]
    public void ReleaseMutex_AllowsReacquisition()
    {
        string name = "ShortpadTests_Release_" + Guid.NewGuid().ToString("N");

        SingleInstanceManager.CheckForOtherInstances(name, out _);
        SingleInstanceManager.ReleaseMutex();

        bool acquired = SingleInstanceManager.CheckForOtherInstances(name, out bool isNew);
        try
        {
            // 退出时未释放互斥锁会让下次启动误判为"已在运行"
            Assert.True(acquired);
            Assert.True(isNew);
        }
        finally
        {
            SingleInstanceManager.ReleaseMutex();
        }
    }

    [Fact]
    public void ReleaseMutex_IsIdempotent()
    {
        // 退出路径可能因异常重复调用，不能因此抛出
        SingleInstanceManager.ReleaseMutex();
        SingleInstanceManager.ReleaseMutex();
    }
}
