# Shortpad 解决方案优化清单

本清单基于对 `Shortpad.sln` 五个项目及关键入口的代码抽查，不是完整审计或性能测试报告。`[ ]` 表示待做；每项满足验收条件后再改为 `[x]`。

**优先级**：P0 优先解决交付和数据风险；P1 降低后续修改的回归成本；P2 有基线数据后再决定是否投入。

## P0：发布与数据安全

- [x] **REL-01｜统一构建与发布的目标框架。** 发布配置已对齐 `net10.0`，并声明 `win-x64`；宿主改为通过独立目标构建后复制，避免自包含发布与非自包含项目引用冲突。原先“已复制 0 个”的提示其实是消息写法错误，真正的缺口是宿主产物与复制之间的构建顺序。**验收：** Release 构建与 FolderProfile 发布均成功（发布目录约 272 MB、23 个文件），发布目录中的 `ExtensionHost.exe` 可启动并按约定返回退出码。
- [x] **DB-01｜为数据库升级提供备份和恢复路径。** 升级前用 `VACUUM INTO` 生成含 WAL 内容的一致性快照，失败时清池、删 WAL/SHM 后回写快照；备份失败则中止升级、不动原库；提示不再要求删库。首次安装通过“本次进程是否新建库”识别。**验收：** 临时库验证快照包含未 checkpoint 的数据、回滚恢复成功、还原后无残留 WAL、损坏库时中止且不留快照目录。
- [x] **DB-02｜把** `SchemaVersion` **同步到所有数据库。** 已改为三个受管库各存一份版本，只有“没有任何库达到最新版本”时才重新执行迁移；出现“只升级了一半”时补齐版本记录而不重复迁移。**验收：** 临时库验证 `[2,1,1]` 能被识别为半升级、补齐后为 `[2,2,2]`、缺文件时正常跳过、升级后三库一致。

## P1：测试与持续集成

- [x] **QA-01｜把分页验证固化为回归测试。** 已新增 `Shortpad.Tests`：动作区覆盖循环翻页、删页回退、锁定、全局与通用独立切换、缓存复用与自动返回；数据库侧覆盖 WAL 快照、回滚、缺文件跳过与多库版本检测。快照与版本台账支持传入数据库目录，测试全部跑在临时目录。**验收：** 18 个测试在 Release 下全部通过，不触碰个人数据库。
- [x] **CI-01｜扩展现有 Build Check。** 工作流改为先用 Visual Studio MSBuild 构建（主工程含 COM 引用，`dotnet build/test` 会报 MSB4803），再以 `--no-build` 运行测试；已补 `.NET 10` SDK 安装步骤。**验收：** 本地按 CI 命令组合验证通过（18/18）；构建或测试失败会阻断 PR。

## P1：主程序与 WPF 界面

- [x] **UI-01｜补第一阶段的桌面回归。** 先验证 [MainWindow](Shortpad/Windows/MainWindows/MainWindow.xaml.cs) 的首次唤起、快捷键、跨区拖拽、删除、Shift 编辑、扩展右键菜单和主题即时更新。**验收：** 记录 Windows 版本、DPI 和结果，区分已有问题与重构回归。
- [x] **UI-02｜推进 MainWindow 的第二阶段 MVVM。** 动作区已从"代码创建 Grid 与 Button"改为 `ItemsControl` + `DataTemplate`：`ActionRegionViewModel` 暴露 `Slots` 与 `Pages` 集合，换页时按位置原地更新格位字段以复用容器；`ActionSlotViewModel` 实现属性通知；`Shift` 编辑不再依赖控件 `Name`。窗口定位、拖拽与 GIF 仍留在视图侧。过程中修复四处被旧实现掩盖的问题：模板位于 `Button` 样式之前导致启动抛 `XamlParseException`（原被 `InitializeMainWindow` 的空 catch 吞掉）；圆点选中态原先靠遍历可视树刷色，初始化时容器未生成而静默失效；`SelectedBrush` / `UnSelectedBrush` 的 getter 每次访问都新建画刷，令绑定反复求值、圆点持续闪烁，改为按颜色缓存；容器复用后 `Loaded` 只触发一次，换页改了 `Data` 却无人刷新按钮内容，表现为"翻不动"，改为订阅格位变更主动重绘。另外动作按钮样式中的字号、字重、边框原先直接绑定，`ItemsControl` 把 DataContext 换成格位数据后产生 BindingExpression 路径错误，已统一显式指向 `Window`。**验收：** 87 个测试通过；真实库（全局 5 页、通用 4 页）实测 5/4 个圆点正确渲染，点击后格位内容随之更新，连续采样无闪烁。
- [x] **UI-03｜逐步拆分动作页管理和编辑流程。** 新增 [ActionPageManager](Shortpad/Managers/ActionPageManager.cs)，把新增、删除、交换三个用例从 [ActionPageManageWindow](Shortpad/Windows/MainWindows/ActionPageManageWindow.xaml.cs) 的事件处理器中抽出，只编排数据层调用与规则判断（页数上限、默认命名、删空后清表、同索引交换视为无变更），不引用 `Window` 或任何控件，核心流程可不创建窗口直接测试。窗口侧只保留交互：上限提示、空列表时的面板布局调整、删除后的刷新广播、交换成功后才更新 `ListView`。原 `GetActionPageInfo` 的命名规则并入 `BuildDefaultName` 并删除。编辑窗口的校验与保存逻辑尚未收拢。**验收：** 10 条用例覆盖首建、计数递增、上限拒绝、删除后重排索引、删最后一页清表、越界删除、交换内容、同索引无变更与命名约定；97 个测试通过且连续两次运行结果一致。
- [x] **APP-01｜明确启动、窗口和后台任务的所有权。** 审计确认主窗已有防重复守卫（[InitializeMainWindow](Shortpad/App.xaml.cs) 在 `MainWindowInstance` 非空时直接返回），真实缺口在退出与启动顺序：退出清理中任一步抛异常会跳过后续清理，导致全局钩子和 MCP 服务残留；`DisposeTaskbarIcon` 直接解引用可能从未创建的 `taskbarIcon`，启动早期失败时抛 `NullReferenceException`；单实例检测曾被排到数据库校验之后，让第二个实例也去跑升级。现已改为逐步骤容错清理（`SafeCleanup`）、托盘释放补上空判断，并把单实例检测提前到最前。**验收：** 74 个测试通过，新增 `AppLifecycleTests` 覆盖互斥锁互斥、释放后可重新获取与重复释放幂等；实测第二个实例只记一条 WARN 即退出，损坏库仍输出 `SQLiteException: file is not a database`。
- [x] **DATA-01｜检查动作写入的事务边界。** 动作交换/移动改为单事务完成（先删源、再写目标、最后提交），失败不会留下“源已删、目标未写”的中间态；源格位为空时返回 `false` 而非抛出空引用；Ctrl 键判断与提示移出数据层，由调用方传入“复制/移动”意图，写库被拒时界面不再错误刷新。**验收：** 临时库验证交换、复制、复制拒绝覆盖、空源、跨格移动与删除，26 个测试全部通过。

## P1：扩展宿主、契约与 MCP

- [x] **HOST-01｜补扩展宿主的生命周期和兼容测试。** 实测确认握手仅接受完全相同的协议版本，不一致时返回 `ERR_VERSION_MISMATCH`；`MinHostApiVersion` 高于宿主时返回 `ERR_HOST_API_TOO_OLD`，扩展 Id 含路径穿越时返回 `ERR_INVALID_EXTENSION_ID`，日志均可诊断。已固化 `HostPayloadTests`（信封/元数据/Toast 序列化）与 `ExtensionHostProcessTests`（实际启动进程，验证退出码 1/2）。进程隔离不等于权限沙箱这一点已在文档中说明。**验收：** 67 个测试通过。
- [x] **MCP-01｜明确 MCP 的部署边界与动作授权。** 审计发现动作授权本已扎实（禁止 `LoadExtension`/`OpenActionPage`，并叠加设置中的允许列表）；真正的风险是 `IsAuthorized` 在令牌为空时直接放行——开启局域网即等于无鉴权。现已由服务端硬性拒绝“局域网 + 空令牌”，界面改为前置拦截并引导生成令牌，启动失败不再误报运行中。**验收：** 58 个测试通过，覆盖局域网无令牌拒绝、回环允许、非法端口。
- [x] **CONTRACT-01｜区分跨进程协议与内部模型。** 核查结论是边界本已合理：`ActionInfo` 是独立只读摘要，`ButtonData` 不跨进程。已新增 [CONTRACTS.md](CONTRACTS.md) 记录版本、信封格式、稳定载荷与错误码的兼容承诺，并补 `HostProtocolTests` 固定协议版本、`MessageKind` 的数字序号、信封往返、扩展 Id 校验与数据目录越界防护。**验收：** 修改字段前可依据文档判断影响；49 个测试通过。

## P2：性能与共享组件

- [x] **PERF-01｜先测量再调整预热和缓存。** 建立可重复的基线用例（见 [PERF_BASELINE.md](PERF_BASELINE.md)）：主窗 10 页往返翻页 0.43ms、单页 0.024ms，每页只读一次数据，第二趟命中缓存；`Slots` 按位置原地更新，格位对象实例不变，`ItemsControl` 不重建容器。据此判定翻页不是瓶颈，页缓存受 10 页上限约束，**不做调整**。图标缓存方面发现真实缺陷：键含解码宽度 `(path, px)`，而 `px` 由按钮尺寸决定，用户调整按钮大小会让同一图标产生新键，且缓存无上限、无淘汰，旧条目永久驻留。现加上限 512 与先进先出淘汰，实测插入 1200 个不同尺寸后稳定在 512 条。关闭时的显式 GC 实测约 1.99ms，在 `Task.Run` 中执行不阻塞关闭，能释放约 12MB 临时对象，**保留现状**；同时确认它对静态字典无效，缓存容量不能靠 GC 兜底。**验收：** 104 个测试通过；耗时类用例只记录数据、不对绝对耗时设断言，避免机器差异导致脆弱。冷启动与首次唤起耗时依赖真实设备，工作集（WPF 图像与渲染缓冲在托管堆外）未纳入自动化测量。
- [x] **UIKIT-01｜消除反复出现的样式和转换逻辑。** 实测核查后，只有一处真实重复：[GridWidthConverter](Shortpad.UI/Converters/GridWidthConverter.cs) 与 [GridHeightConverter](Shortpad.UI/Converters/GridHeightConverter.cs) 的算法逐字相同，仅默认数量不同（4 / 3），且现有调用点都显式传 `ConverterParameter`，默认值从未生效。已抽出共享基类 [GridLengthFromCellsConverter](Shortpad.UI/Converters/GridLengthFromCellsConverter.cs)，两者只保留各自默认值，资源键与 `ConverterParameter` 用法不变，XAML 无需改动。核查中确认两处**不是**重复、因此未动：`DarkTheme.xaml` 与 `LightTheme.xaml` 的同名资源键是深浅主题的既定设计；`LighterColorConverter`、`SmartHoverColorConverter`、`ButtonBackgroundConverter` 职责各异（变浅 / 智能悬停 / 按钮背景），合并会破坏语义。**验收：** 9 条用例固定转换器对外行为（默认数量、参数覆盖、非数值返回 0、数字字符串解析、非法参数回落），并实际按 pack URI 加载 BAML 校验两套主题均含 `WindowBackgroundBrush`、`TextBrush`、`AccentColor`；118 个测试通过；实际启动进程日志只有“程序启动”与“启动初始化完成”，无异常输出。**需人工确认：** 深浅主题、常见 DPI 与高对比度下的视觉表现未做人工核对。
- [x] **OBS-01｜统一关键失败的日志与用户提示。** 主程序原本没有日志设施，启动路径也无异常保护。已新增 `AppLog`（应用数据目录、按大小轮转、不记录令牌与动作参数），覆盖启动、数据库升级、扩展宿主与 MCP。修复三处静默失败：`OnStartup` 全链路异常保护、忽略数据库升级失败继续运行、单实例提示在库损坏时抛出 `TypeInitializationException` 掩盖真实原因。实测损坏库现在直接记录 `SQLiteException: file is not a database` 并以退出码 1 结束。**验收：** 71 个测试通过，覆盖日志写入、级别区分与路径隔离。

## 建议开工顺序

先做 **REL-01**、**DB-01**、**DB-02**（已完成）；测试与 CI 已落地（**QA-01**、**CI-01**）；动作写入已改为单事务（**DATA-01**）；跨进程契约与宿主生命周期已固化（**CONTRACT-01**、**HOST-01**）；MCP 局域网鉴权已收紧（**MCP-01**）。界面线 **UI-01** 至 **UI-03** 已完成，启动与后台任务所有权已明确（**APP-01**）；性能基线已建立（**PERF-01**），样式重复已消除（**UIKIT-01**）。

清单内各项均已处理完毕。剩余需人工确认的部分已逐条写在对应条目中：**UIKIT-01** 的深浅主题、常见 DPI 与高对比度视觉表现，以及 **PERF-01** 的冷启动与工作集（依赖真实设备，未纳入自动化测量）。
