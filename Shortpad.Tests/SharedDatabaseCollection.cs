using Xunit;

namespace Shortpad.Tests;

/// <summary>
/// 使用应用默认数据库目录的测试集合。
/// 这些用例共用 AppPathHelper.DatabaseFolder，且部分用例在结束时清空该目录，
/// 并行执行会互相删掉对方正在使用的库，表现为随机失败。归入同一集合后串行运行。
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedDatabaseCollection
{
    public const string Name = "SharedDatabase";
}
