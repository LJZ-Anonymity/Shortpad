using Xunit;

// 本测试程序集里多个集合都会触达同一份应用状态：
// SharedDatabase 会清空数据根目录，Wpf 会创建 Application 并触发 AppStateManager 静态构造。
// xUnit 默认允许不同集合并行，两边同时打开/删除同一个库就会随机报
// “no such table”，且失败点并不固定，很难定位。
// 这些用例本身都是毫秒级，串行执行的代价远小于随机失败带来的排查成本。
[assembly: CollectionBehavior(DisableTestParallelization = true)]
