using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 需要创建 WPF 控件或 Application 的测试集合。
/// 这类用例会建立自己的消息循环与布局过程，同一进程内并行执行会互相干扰
/// （实测表现为容器数量断言偶发不符），因此归入同一集合串行运行。
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WpfCollection
{
    public const string Name = "Wpf";
}
