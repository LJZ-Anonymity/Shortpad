# 资源所有权检查

判断依据是对象是否拥有需要确定性结束的资源或订阅。普通托管引用由 GC 回收，借用的共享对象由其拥有者负责关闭。

| 对象 | 结论 |
| --- | --- |
| ActionManager | 只借用启动器和共享 ModuleLoader，移除无实际清理的 IDisposable 和调用处 using。宿主仍由 ModuleLoader 管理。 |
| DatabaseUpdateManager | 升级期间的连接由各操作局部管理，移除仅设置标志的 Dispose。 |
| FloatingActionWindowViewModel | 没有订阅或拥有待释放资源，移除空 Dispose。 |
| FileImportPipe | 拥有取消源和后台任务。退出时取消，后台任务结束后释放取消源，重复释放安全。 |
| FloatingActionPageWindowViewModel | 关闭时清空绑定集合，保留关闭清理。 |
| RadialInputHost | 停止轮盘并注销系统显示事件，保留清理。 |
| McpViewModel | 取消探针并注销服务状态事件，保留清理。 |
| OperationSubmenuController | 停止计时器并关闭弹出层，保留清理。 |
| PluginHostHandle | 持有管道、流、取消源及进程，必须释放。 |
| ButtonDatabase、ActionPageDatabase、ActionPageManager | 数据库包装器的 Dispose 为空，管理器仅转发空清理。连接由调用方或方法内的 using 持有。现有调用较多，本轮保留兼容接口，后续可按模块移除。 |

以上是源码所有权审查，不能代替长时间运行的内存与句柄测量。
