# 分阶段开发与验收记录

## P0 项目整理（2026-12-25）

- 扩展宿主项目、命名空间和产物统一为 Shortpad.ExtensionHost，主程序构建复制及运行时定位同步更新。
- 设置页面位于 Views/Settings，MCP 运行状态位于 Services/Mcp。设置导航及主题行为保持原有设计。
- Visual Studio MSBuild 串行构建测试项目及其依赖成功。隔离输出中的宿主进程、设置窗口导航、双主题控件、搜索防抖、轮盘纯状态机、MCP 搜索会话和安全配置定向测试共 60 项通过。
- 物理可用内存最低 4.79 GiB。构建有既有 SQLite RID 的 NETSDK1206 警告。
- 测试使用隔离临时数据。尚未验证第三方扩展完整生命周期、真实全局钩子或生产应用运行。

## 后续顺序

1. SearchWindow 先验证隔离 WPF 入口和输入生命周期，再逐步引入统一模型、动作及应用提供者和限量排序。
2. 轮盘先验证合成输入路由及旧快捷键语义，再考虑默认关闭的 WPF 展示和映射。
3. MCP 使用隔离回环协议测试，随后评估单动作权限与稳定身份。
4. 在上述改动需要时抽离平台边界，保留 Windows 实现。

设计见 [搜索](../design/SEARCH_WINDOW_FLOW_INTEGRATION.md) 和 [轮盘](../design/RADIAL_MENU_DESIGN.md)。
