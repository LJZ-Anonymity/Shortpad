# Shortpad SearchWindow × Flow Launcher 集成设计

**状态：设计提案；P1 查询生命周期最小切片已实施；100ms 防抖已通过隔离完整构建与定向测试，实际窗口待验收。** 2026-12-23 基于 Shortpad（提交 `92a2386`）和 Flow Launcher（提交 `58b799721`）本地代码只读审查。推荐保留 Shortpad 当前 WPF 界面及动作系统，将 SearchWindow 改造为独立、可扩展的多来源搜索管线；从 Flow 选择性复用算法和成熟功能，不引入完整宿主。

# 1. 已核实的代码基线

- Shortpad 工作树：`Shortpad 仓库根目录`；WPF、.NET 10、SQLite，目标 Windows 10.0.17763。

- Flow 工作树：`Flow.Launcher 本地参考工作树`；WPF、.NET 9，目标 Windows 10.0.19041；插件 SDK 5.3.2。

- 两个根许可证均 MIT。移植时保留原版权及许可证声明，并逐一核对引入的第三方依赖许可；不要仅因主仓库采用 MIT 就假定插件、品牌资源及依赖也全部相同。

- 原项目未改动，未触发构建、依赖还原或实际运行；审查结论不是通过测试的实现结果。

# 2. 原有 SearchWindow 与可复用基础

`Shortpad/Windows/MainWindows/SearchWindow.xaml.cs` 的 `SearchBox_TextChanged` 同步触发查询，`AddResultButton` 调用 `ButtonDatabase.GetButtonsByTitle`（逐表 LIKE），每次清空和重建按钮并反序插入。`SearchBox_KeyDown` 的 Enter 固定触发 Bing。缺少统一评分、查询取消和异步结果合并。`PERF_BASELINE.md:100` 记载 150ms 防抖、后台取消代数及 32px 图标，但当前 SearchWindow 尚未实现对应机制。

| 能力 | 复用入口 | 接入方式 |
|---|---|---|
| 应用索引 | `Managers/Platform/AppManager.cs:91–114` / `LoadAllApplicationsAsync` | 后台预热、缓存；初次加载不阻塞 UI |
| 应用模型 | `Models/AppInfo.cs` | 转为统一搜索结果；Name/Location/Icon/Tag |
| Shortpad 动作 | `ButtonDatabase.GetButtonsByTitle`、`ActionManager.DoActionAsync(data, tableName)` | 保留原数据和动作语义 |
| 动作匹配 | `McpActionService.SearchByName` | 对照现有分词、缩写行为 |
| 执行器 | `IActionLauncher`、`ProcessActionLauncher` | 只在选中结果后调用打开文件、网页、URI、UWP |
| 图标 | `ButtonManager.LoadIconSource`（约第528行） | 尺寸解码、冻结图标、512项缓存 |

# 3. 搜索系统设计

新增 `Search` 模块（目录及类型名为建议，实施前按仓库规范调整）。建议拆分 SearchQuery、SearchResult、ISearchProvider、SearchCoordinator、SearchRanking、SearchWindowViewModel 与 SearchResultExecutor；不要在数据库层或 UI 控件内实现所有提供者逻辑。

```csharp
public interface ISearchProvider
{
    string Id { get; }
    Task<IReadOnlyList<SearchResult>> QueryAsync(
        SearchQuery query,
        CancellationToken cancellationToken);
}
```

SearchQuery 建议包括 RawText、NormalizedText、ActionKeyword、QueryGeneration 和 MaxResults。SearchResult 建议包括稳定 ID、ProviderId、Title、Subtitle、IconKey、MatchPositions、Score、ActionDescriptor、ContextActions。执行描述只保存受控动作参数，不在搜索阶段执行任意命令。

## 查询生命周期

1. 输入变化 → 100ms 防抖，立即取消上一轮 CancellationTokenSource。

2. 为每轮生成单调递增的 QueryGeneration；即使提供者忽略取消，过时结果也不得覆盖新查询。

3. 解析普通搜索或前缀：`f:` 文件、`>` 命令、`=` 计算器（建议，保留可配置性）。

4. 在后台限制并发执行提供者，独立捕获异常、设置超时；慢提供者不阻塞已有结果。

5. 合并去重、按稳定键排序；先显示约 30–50 条，必要时分页或按需加载。匹配分数、使用频次、用户选择的提供者权重和置顶行为分别建模。

6. UI 线程更新绑定集合，使用虚拟化 ListBox，避免每个按键反复重建全部按钮。上/下选择、Enter 执行选中结果，Esc 关闭，Tab 补全；无结果时网页搜索仅作为明确的可选结果。

7. 只有实际点击或确认才执行动作；持续输入、选中变化和提供者初始化不得自动运行命令。保留原有窗口、右键菜单及动作数据语义。

# 4. Flow Launcher 选择性复用清单

| 目标 | Flow 代码入口 | 方案 |
|---|---|---|
| 前缀和路由 | `Flow.Launcher.Core/Plugin/QueryBuilder.cs` | 参考逻辑，自建路由 |
| 查询并行、取消 | `Flow.Launcher/ViewModel/MainViewModel.cs` / `QueryResultsAsync` | 参考，不复制 ViewModel |
| 合并评分 | `UpdateResultView`、`ResultsViewModel` | 参考频次、插件权重和置顶 |
| 模糊匹配 | `Flow.Launcher.Infrastructure/StringMatcher.cs` | 适配为独立 Matcher，保留匹配位置 |
| 拼音/缩写 | `PinyinAlphabet.cs` | 解耦 Settings、DI、资源及索引映射；ToolGood.Words.Pinyin 3.1.0.3 待兼容/许可核对 |
| 文件索引 | Explorer 插件 `SearchManager.cs`、`WindowsIndex`、`EverythingSearchManager` | 优先 Windows Search，可选 Everything |
| 计算器 | Calculator 插件 | 参考表达式解析和结果；Mages 3.0.1 待核对 |
| 命令与网址 | Shell、URL、WebSearch | 优先使用 Shortpad 已有执行器 |

# 5. 三种集成方式决策

- **推荐：Shortpad 原生 Provider + 选择性移植。** 维护成本较低，保留现有 .NET 10 和 Windows 版本基线；可以单独测试与逐步替换。需重建少数 Flow 专用依赖。

- 直接引用 Flow Core：不推荐。Core 涉及 Fody/PropertyChanged、StreamJsonRpc、Squirrel 等宿主耦合；两个项目最低系统版本不同。插件 SDK 并不包含完整搜索引擎。

- 独立 FlowCompatHost：作为第三方插件兼容的后续选项。`PluginInitContext`、`IPublicAPI`、设置、日志、图标及查询重入均需适配；`Query` 部分成员为 internal init，`Result` 含 WPF 类型及执行委托，不可直接跨进程序列化。可参考 Shortpad 已有 ExtensionHost 命名管道设计，但不破坏现有协议 v4。采用 query/cancel/results/resultId/execute 类型化契约、请求 ID、超时和错误边界。独立进程不是权限沙箱，仅运行可信插件，执行动作必须经用户确认。

# 6. 增量开发计划与验收门槛

| 阶段 | 范围 | 验收 |
|---|---|---|
| P0：现状固定 | 阅读项目 AGENTS.md、PERF_BASELINE、现有测试；确认工作树状态 | 记录启动与原动作/Enter/Bing行为、性能基线；未改代码 |
| P1：原生管线 | SearchCoordinator、统一结果模型、现有动作和应用 Provider；网址/命令为显式结果 | 快速连续输入不出现旧结果；空结果可解释；键盘导航正常；原动作执行不回归；首轮应用索引不冻结 |
| P2：搜索质量 | 模糊匹配、拼音首字母、原字符高亮、历史频次；计算器 | 中文/英文缩写、大小写、同名项、Unicode边界测试；稳定排序；非法表达式只显示错误 |
| P3：系统检索 | Windows Search，Everything 可选，浏览器书签按需授权 | 未安装索引服务时优雅降级；取消/超时不阻塞其他提供者；文件访问和执行分离 |
| P4：插件兼容 | 仅确认真实需求后设计 FlowCompatHost | 协议取消、崩溃恢复、结果ID过期、插件无响应；不能由输入直接造成外部动作 |

## 首版建议的自动化测试与实机验收

- 纯单元测试：防抖与代数、取消链路、提供者抛异常、排序和去重、空查询、匹配高亮、前缀解析、超时；使用可控 fake provider，避免真实命令。

- WPF 实机：在 Shortpad 原有运行入口验证窗口开启、Esc、上下箭头、Enter、Tab、右键、原有置顶行为；记录快速输入的 UI 响应并比较基线。

- 应用索引与文件：后台预热可取消；对没有权限或没有索引的目录安全降级。默认不索引敏感资料。

- 迁移原则：P1 验证后再开始下一阶段；保留原入口可回滚；先用本地现有依赖，避免不必要 NuGet 还原和大范围源码复制。各阶段完成后记录实际测试、未验证项和依赖许可。

# 7. 依据与待确认

本地审阅的入口已列在前文。[Flow Launcher 官方仓库](https://github.com/Flow-Launcher/Flow.Launcher)；后续实施时应以本地确切提交源码和许可证为准。需要补测：SearchWindow 的真实 UI 响应、AppManager 首轮索引耗时、拼音组件能否与 .NET 10/Windows 17763 兼容、第三方插件需求及相关许可。当前电脑连接后续中断，未运行或编译任何源码；这些属于待验证的技术方案，而不是实施结果。

# 8. P1 首个最小切片：已实施与独立验证（2026-12-23）

**仅完成查询生命周期的最小改动，不代表 P1 全部功能完成。** 保留原有 SearchWindow 控件、动作、排序与 Enter→Bing 行为；尚未新增应用搜索 Provider、统一结果模型、虚拟化 UI、拼音匹配或其他 Flow 功能。

| 文件 | 本次变更 |
|---|---|
| `Shortpad/Helpers/Common/DebouncedQueryCoordinator.cs`（新增） | 150ms 防抖、取消上次 CTS、查询代数、单飞后台任务、调用线程上下文回发、旧结果及旧查询异常防护 |
| `Shortpad/Windows/MainWindows/SearchWindow.xaml.cs` | 输入变化清除旧动作按钮，空输入、占位文本和关闭窗口时停止查询；仅当前输入可发布结果；原动作、右键、URL、Bing 等交互保留 |
| `Shortpad/Database/Core/ButtonDatabase.cs` | 保留原公开签名及 SQL，新增内部 CancellationToken 重载，在表和行边界检查取消；独立连接在后台查询线程使用，不跨线程传递 reader 或连接 |
| `Shortpad.Tests/DebouncedQueryCoordinatorTests.cs`（新增） | 取消防抖旧请求、非协作查询不重叠且不发布旧结果、关闭/取消丢弃结果、当前异常后下一查询可用，共四项测试 |

## 实际验证结果

- 用本机 .NET 10 SDK 的 Roslyn 编译器、现存本地 xUnit DLL，直接编译协调器及四个新增测试源码，不还原依赖；独立执行 **4/4 通过**。
- 使用真实 WPF Dispatcher 的隔离测试通过：默认防抖实测 155ms，调用线程 2、查询后台线程 5、结果回到 UI 线程 2。
- 验证程序和输出均在 `独立本地验证目录`。没有调用 Codex/Work、下载依赖、启动 Shortpad、运行真实动作、访问用户 SQLite 数据库或修改现有应用二进制。
- Git 差异检查通过（保留原文件 CRLF 行尾）；未提交或推送。

## 尚未验证及下一步

- 完整 Shortpad 工程构建、真实 SearchWindow 的交互与原数据库查询未运行，不能认为实机验收已完成。
- 取消检查为协作式，SQLite 已阻塞的同步调用无法立即中断。单飞保护仅作用于单个窗口/协调器实例，旧查询结果不会发布；待实机检验高并发关闭/重开窗口场景。
- UI 仍逐个创建原有结果按钮、未限制结果数；错误图标、应用索引、统一排序及键盘导航保留到后续增量阶段。
- 下次开发先执行现有隔离测试、完成完整工程构建并用脱敏测试数据验收原窗口（快速输入/清空、关闭、Enter、右键、原动作），再继续 P1 的其他功能。不得把这次独立验证写成完整工程测试通过。

# 9. P1 防抖参数调整（2026-12-23）

按需求将默认防抖由 150ms 调整到 100ms，保留取消、单飞、代数校验及 UI 发布逻辑不变；第 8 节的 150ms 实测保留为历史记录。默认值回归测试新增。

- Visual Studio MSBuild 串行、不还原依赖的完整 Debug 方案编译成功（隔离输出 `独立本地验证目录\isolated-bin`）；原 Debug 输出被正在运行的 Shortpad/ExtensionHost 锁定，未关闭进程或替换原程序。
- 隔离 testhost 定向测试 48/48 通过：防抖 5 项、网址与命令解析 42 项、临时 SQLite 动作检索 1 项；独立 Roslyn 测试亦为 5/5，真实 WPF Dispatcher 测得 108ms（查询线程 5、UI 发布线程 2）。
- Git CRLF 差异检查通过；没有启动真实 SearchWindow，未验证真实窗口快速输入、键盘导航或动作执行，也未访问用户真实 SQLite 数据。未提交/推送（100ms 改动位于上轮尚未跟踪的文件中，不混合提交）。

# 10. macOS 同类产品与 Shortpad 的差异化方向（2026-12-24）

**状态：产品设计参考，非新增功能承诺。** Shortpad 继续以 Windows 原生、场景化快捷动作面板为核心；SearchWindow 是同一套动作的第二入口，而非另一个独立启动器。Raycast 已有 Windows 版本和跨平台扩展方案，单纯复制搜索界面不足以形成差异。以下仅比较官方公开文档描述的能力，未在 macOS 实测，不作性能或授权范围推断。

| 产品 | 已核实的能力 | 对 Shortpad 的具体启发 |
|---|---|---|
| [BetterTouchTool](https://docs.folivora.ai/docs/floating-menus/overview/) | 可按手势/鼠标/快捷键呼出浮动菜单，按前台应用定制，支持通过 JSON 生成菜单 | 优先改进现有键鼠呼出面板、场景切换、子菜单与配置模板；保持原场景/分页/热键兼容 |
| [Raycast](https://www.raycast.com/) | 全局应用和文件搜索、快捷命令、扩展；[MCP](https://manual.raycast.com/ai/model-context-protocol) 可接入外部工具，亦可向本地 AI 应用暴露 Raycast 能力 | 参考快速搜索与统一 Action Panel；让 AI 复用 Shortpad 同一动作服务，而非另造 AI 专用执行链 |
| [Keyboard Maestro](https://wiki.keyboardmaestro.com/manual/Macro_Triggers) | 宏的触发器和动作序列、按应用生效的浮动面板 | 长期可提供结构化动作序列、参数与错误处理；不要在未明确真实需求前复制完整宏引擎 |
| [Alfred Powerpack](https://www.alfredapp.com/powerpack/) | 搜索、热键、关键词、可视化工作流和自定义操作 | 参考查询前缀、结果的次级动作和简单工作流；保留 Shortpad 按钮面板 |
| [Hammerspoon](https://www.hammerspoon.org/) | 通过脚本桥接系统 API，支持热键、窗口、输入等自动化 | 参考可扩展平台接口；不把脚本运行能力默认暴露给 MCP 或隐式执行 |

## 产品定位与下一阶段优先级

- **动作面板优先。** 已有全局、通用、任务栏、桌面等场景，进一步统一快捷键呼出、场景联动与搜索入口。采用现有 ProcessSceneIndex、ActionRegionViewModel、ButtonDatabase 及动作服务，避免再建一套数据库或场景识别链。
- **搜索入口补齐现有 P1/P2。** 先完成真实 WPF 验收及统一动作/应用结果模型，再做模糊匹配、拼音、排序、次级动作。保留 100ms 防抖、取消和过期结果保护，不为了竞品外观改变已有按键语义。仅在真实用户需要时接入文件索引和第三方插件（原 P3/P4）。
- **MCP 是可验证的扩展入口，而不是自动授权。** 依据 [CONTRACTS.md](../architecture/CONTRACTS.md)，本地 HTTP /mcp、shortpad_search 与 shortpad_run 已有稳定合约；先改善只读动作发现、场景筛选、可执行类型提示及结果可信度。复用 IMcpActionService 和稳定动作 ID，不把 ButtonData、敏感参数或令牌交给外部客户端。保留默认回环监听、局域网 Bearer、限流、动作白名单和日志边界。模型建议不等于用户授权；涉及文件写入、启动任意命令、外部通信等新增能力必须有显式权限、范围和确认，不能以 MCP 扩展为由放宽现有禁止类型。优先通过既有测试框架验证，后续才评估可选的 MCP 客户端或动作编排。
- **避免项目范围膨胀。** 竞品不是新增任务清单；本轮不提议重写 WPF、引入 Rust 或全量迁移插件。Mac 适配需要替换 Win32 hooks、ShellExecute、COM/UWP/快捷方式和命名管道等平台依赖，先保留 Actions/Contracts、搜索与权限策略的可移植边界；有真实跨平台需求再选择 UI 技术。竞品功能仅作行为参考，复制任何第三方源码或素材必须单独核实许可。

## 低成本验收建议

1. 在隔离测试数据中验证同一动作能经面板与 SearchWindow 找到并按相同权限触发，场景变化不产生错误动作或旧结果；快速输入、Esc、Enter、右键不回归。
2. MCP 搜索仅返回只读摘要；对同名动作正确区分 ID 与场景，执行前提示目标/类型并拒绝缺失、过期、未知及不在允许列表中的动作；使用现有 McpServerSecurityTests / HostProtocolTests 扩充回归。
3. 对比旧版与新版呼出延迟、查询 p50/p95、空闲物理驻留内存及热路径分配；明确合成与实机基线，不因单一机器数据承诺竞品级性能。先增量、测试、可回滚，确认每一步实际价值后再排下一阶段。

## P1a 实施记录（2026-12-25）

统一搜索核心位于 Shortpad.Search，Windows 提供者位于 Shortpad/Services/Search。窗口保留动作右键及执行入口，增加应用结果。支持限量排序、取消、子序列及拼音匹配。隔离 WPF 窗口与临时 SQLite 数据测试通过，55 项定向测试通过。真实应用枚举覆盖和实际启动仍待人工验收，未启用文件索引。
