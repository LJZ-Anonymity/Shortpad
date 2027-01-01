# 平台拆分验证

## Windows 定向验证（2026-12-31）

- 使用 VS MSBuild 单线程构建隔离 Debug，主程序构建通过。未替换正在运行的程序。
- `Shortpad.Actions.Tests` 44 项、`Shortpad.Data.Tests` 2 项通过。
- 主程序定向测试中，输入映射、钩子生命周期模拟、输入路由、轮盘、自启动、进程身份和文本粘贴共 32 项通过。另有启动器及内置图标提取 3 项通过。
- 本机 VSTest 启动时访问父进程被拒绝，改用官方 xUnit 2.9.3 控制台运行同一测试程序集。图标测试需将控制台运行器放到隔离程序输出目录，确保 `AppContext.BaseDirectory` 指向被测产物。没有修改项目测试依赖。

上述测试覆盖模拟边界及 Windows 上的图标提取。尚未验证真实全局钩子、输入注入、跨屏焦点、用户注册表变更或实际外部动作。Linux 和 macOS 的构建与运行也尚未验收。

## 可移植测试入口

- 纯搜索测试位于 `Shortpad.Search.Tests`，Windows 搜索提供者集成测试仍留在 `Shortpad.Tests`。
- `portable-tests.yml` 在 Windows、Linux 和 macOS 分别串行运行动作、搜索及数据测试。工作流提交后需查看各平台的实际结果。
- 本机搜索测试 24 项、Windows 搜索提供者测试 2 项通过；Windows 测试项目隔离 Debug 构建成功。标准 VSTest 在本机仍被拒绝访问父进程，定向验证使用 xUnit 控制台。

## Unix 启动适配

`Shortpad.Platform.Unix.Tests` 使用模拟文件和路径查询验证启动计划，不启动外部程序。Linux/macOS 的系统关联、实际进程启动和桌面交互仍需在对应系统验证。

Windows 本机隔离构建无警告，5 项启动计划测试通过。CI 矩阵已加入该项目，远端结果待验证。

Unix 应用发现补充后，合计 14 项 Unix 测试通过。测试使用临时目录模拟桌面项覆盖、可见性与应用包布局，尚未验证真实 Linux/macOS 应用目录。

平台路径策略的 7 项测试通过，主程序隔离 Debug 构建成功。未修改用户的实际路径配置或数据目录。

## 插件宿主核心

- 7 项定向测试通过，覆盖初始化失败清理、重试、旧插件停止、取消能力协商及回调异常。
- Windows 主程序和插件宿主隔离 Debug 构建成功，输出包含 `Shortpad.PluginHost.Core.dll`。仍有既有 NETSDK1206 警告。
- 本次未启动真实插件。Windows 管道、调度及插件加载仍由现有宿主负责，Linux/macOS 宿主尚未实现；三平台 CI 结果待推送后验证。
