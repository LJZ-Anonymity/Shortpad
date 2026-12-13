# Shortpad 解决方案优化清单

本清单基于对 `Shortpad.sln` 五个项目及关键入口的代码抽查，不是完整审计或性能测试报告。`[ ]` 表示待做；每项满足验收条件后再改为 `[x]`。

**优先级**：P0 优先解决交付和数据风险；P1 降低后续修改的回归成本；P2 有基线数据后再决定是否投入。

## P0：发布与数据安全

- [ ] **REL-01｜统一构建与发布的目标框架。** [主项目](Shortpad/Shortpad.csproj) 已使用 `net10.0-windows10.0.17763.0`，但 [FolderProfile](Shortpad/Properties/PublishProfiles/FolderProfile.pubxml) 的目标框架和输出目录仍写着 `net8.0`。对齐 SDK、TFM 和 `win-x64` 发布配置，并复核 ExtensionHost 的复制目标，避免依赖旧 `bin` 内容。**验收：** 从干净检出执行 Release 构建和发布，在干净 Windows 环境启动发布物，并加载一个示例扩展。
- [ ] **DB-01｜为数据库升级提供备份和恢复路径。** [升级入口](Shortpad/Database/Upgrade/DatabaseUpdateManager.cs) 失败时仍提示用户删库；无版本记录时直接写入最新版本，需确认是否会误判历史数据库。使用脱敏旧库样本区分首次安装与旧库升级，明确多文件升级中途失败如何恢复。**验收：** 新建库、旧库升级、故障后重启和恢复均不丢失动作及设置；错误提示不要求删库。

## P1：测试与持续集成

- [ ] **QA-01｜把分页验证固化为回归测试。** 上一轮只运行了临时替代数据源测试，未保留测试工程。围绕 [动作区 VM](Shortpad/Windows/MainWindows/ActionRegionViewModel.cs) 覆盖循环翻页、删页回退、锁定、全局与通用独立切换、同批刷新不丢失；为数据库迁移补独立临时库测试。**验收：** Windows CI 能重复运行，不触碰个人数据库。
- [ ] **CI-01｜扩展现有 Build Check。** [工作流](.github/workflows/CodeMerging.yml) 目前只还原并构建。固定可复现的 SDK 版本，保留 WPF/COM 所需的 Visual Studio MSBuild；在 PR 中跑测试，并在发布流程验证产物。**验收：** 构建或测试失败能阻止合并，发布物可供下载验证。

## P1：主程序与 WPF 界面

- [ ] **UI-01｜补第一阶段的桌面回归。** 先验证 [MainWindow](Shortpad/Windows/MainWindows/MainWindow.xaml.cs) 的首次唤起、快捷键、跨区拖拽、删除、Shift 编辑、扩展右键菜单和主题即时更新。**验收：** 记录 Windows 版本、DPI 和结果，区分已有问题与重构回归。
- [ ] **UI-02｜推进 MainWindow 的第二阶段 MVVM。** 在 UI-01 通过后，用 `ItemsControl` 和模板绑定动作格位、分页圆点及标题。先适配依赖 `Name` / `Tag` 的 [ButtonManager](Shortpad/Managers/ButtonManager.cs)，再移除动态控件的身份约定；窗口定位、原生拖拽和 GIF 仍留视图侧。**验收：** 保持两区布局、交互和按需加载，比较首次唤起耗时，不做全量重写。
- [ ] **UI-03｜逐步拆分动作页管理和编辑流程。** 优先从 [ActionPageManageWindow](Shortpad/Windows/MainWindows/ActionPageManageWindow.xaml.cs) 提取新增、删除、交换、移动动作页的用例；再收拢编辑窗口重复的校验与保存逻辑。**验收：** 核心流程可不创建 `Window` 测试，窗口只负责交互和反馈。
- [ ] **APP-01｜明确启动、窗口和后台任务的所有权。** 从 [App.xaml.cs](Shortpad/App.xaml.cs) 与 [AppStateManager](Shortpad/Managers/AppStateManager.cs) 划分输入监听、主窗唤起和退出清理；分步替代静态窗口引用，不先引入大范围 DI 重写。**验收：** 重复唤起不创建重复主窗，退出后没有残留监听或未回收的后台服务。
- [ ] **DATA-01｜检查动作写入的事务边界。** 从 [ButtonDatabase](Shortpad/Database/Core/ButtonDatabase.cs) 的动作交换、跨表移动和删页着手，核对多个写操作失败时是否留下部分结果；将 Ctrl 键判断和提示从数据层移出。**验收：** 使用临时库验证失败后两端动作和页索引一致。

## P1：扩展宿主、契约与 MCP

- [ ] **HOST-01｜补扩展宿主的生命周期和兼容测试。** 围绕 [ExtensionHost](ExtensionHost/Program.cs) 与 [Contracts](Shortpad.Contracts) 验证握手版本、超时、取消、宿主异常退出和应用退出；明确进程隔离不等于权限沙箱。**验收：** 宿主失败能明确反馈、释放资源，协议版本不相容时能诊断原因。
- [ ] **MCP-01｜明确 MCP 的部署边界与动作授权。** [MCP 服务](Shortpad.Mcp/McpServerManager.cs) 默认回环监听，并有 LAN 选项及鉴权、限流逻辑。复核局域网模式的传输保护、非空凭据、动作授权和日志脱敏，不把桌面面板中的所有动作默认视为可远程执行。**验收：** 本地默认行为不变；LAN 模式的启用条件明确，未授权请求被拒绝；测试使用无副作用的替代动作服务。
- [ ] **CONTRACT-01｜区分跨进程协议与内部模型。** 审查 [Shortpad.Contracts](Shortpad.Contracts) 的协议 DTO、动作模型和接口，记录兼容承诺；先添加代表性消息的序列化回归，再考虑拆分或改名。**验收：** 修改字段前能判断对旧版扩展宿主及调用方的影响。

## P2：性能与共享组件

- [ ] **PERF-01｜先测量再调整预热和缓存。** 给冷启动、首次唤起、连续翻页及常驻内存记录基线。对 [ButtonManager](Shortpad/Managers/ButtonManager.cs) 图标缓存和主窗页缓存评估容量、失效与峰值，再决定是否调整；验证关闭时显式 GC 是否有收益。**验收：** 同配置重复测量，能比较耗时与内存，避免为单一指标牺牲交互。
- [ ] **UIKIT-01｜消除反复出现的样式和转换逻辑。** 在 [Shortpad.UI](Shortpad.UI) 中优先合并已确认重复的按钮模板、资源键和布局转换器，保持主题资源兼容，不顺带统一所有窗口。**验收：** 深浅主题、常见 DPI 和高对比度下检查结果，无新增绑定错误。
- [ ] **OBS-01｜统一关键失败的日志与用户提示。** 优先覆盖升级、扩展宿主、MCP 和主窗初始化；日志保留足够的诊断上下文，但不记录令牌或敏感动作参数。**验收：** 能从日志区分配置、环境和程序错误，用户提示包含可执行的下一步。

## 建议开工顺序

先做 **REL-01** 和 **DB-01**；随后把 **QA-01** 纳入 **CI-01**。界面线可并行做 **UI-01**，通过后再开始 **UI-02**。性能和样式整理不阻塞发布及数据修复。
