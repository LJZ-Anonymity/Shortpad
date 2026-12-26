# Shortpad 轮盘菜单与输入路由设计（待实现）

> 2026-12-24 更新。仅设计、未改动源码、未构建/启用全局钩子/热键。本轮保留正在运行的 Shortpad 及现有 SearchWindow 方案；后续交给原 Shortpad 开发会话推进。电脑空闲后先做独立、可复验的小步实现。

## 1. 产品边界与交互

- 轮盘是既有快捷动作的**另一个入口**，不是取代普通面板、搜索或 MCP。第一版固定八个方向、可配置独立触发键；默认关闭，用户明确选择触发键后才启用。不得抢占现有鼠标中键/X1/X2、Ctrl+右键、普通键盘唤出设置；发生冲突先提示，不能自动更改旧绑定。
- 按下独立触发键，记录鼠标锚点、当前前台窗口/进程、有效场景和当前配置版本；显示不抢焦点的轮盘。移动只改变高亮，不执行动作。越过启动移动阈值后，释放该**同一个物理触发键**，按释放点方向提交至多一个有效选项。
- 中心死区内、未越过移动阈值、空槽、禁用槽、切换窗口/场景失效、Esc、托盘暂停、锁屏、失去捕获或超时，均取消；不自动执行最后一次高亮，不自动打开普通面板，不重放按键。释放取消手势的触发键后才可以开始下一次手势。
- 初始建议：死区半径 12 DIP、启动移动阈值 20 DIP、最长手势 10 秒（都只是首版可配置默认值，不是最终视觉尺寸）。要求 0 ≤ 死区 ≤ 启动阈值、数值有限且期限为正；错误配置拒绝启用，保留上一次有效配置。
- 轮盘只支持本机人工交互；不把模拟输入、远程扩展调用或普通 MCP 请求自动变为触发手势。暂不支持多级轮盘、每个方向的滑动子动作或长按连续执行。

## 2. 与现有代码的关系

| 现有组件 | 复用与限制 |
|---|---|
| Shortpad/App.xaml.cs（全局钩子与按键判定区，约 419 行起） | 目前持有 SharpHook 8.0.3 的 TaskPoolGlobalHook，订阅 KeyPressed/Released 与 MousePressed/Released，采用按下时间、_downKeys 和现有 CanProcessHook() 逻辑。轮盘不直接侵入或替换这一段，先抽出纯逻辑及测试，后续由同一输入路由承接既有正常唤出、外部点击隐藏、暂停和轮盘。 |
| Shortpad/Managers/ProcessSceneIndex.cs | 复用既有完整进程路径归一化与进程场景内存索引。调用范围仅匹配前台窗口一次；索引未就绪、进程查询失败或黑名单明确拦截时，按现有安全规则取消或采用明确全局策略，不能猜测进程名称。 |
| Shortpad/Database/Core/ButtonDatabase.cs；Shortpad/Managers/ActionManager.cs | 复用按钮表标识（tableName，ButtonID）和现有 GetButtonDataByID、DoActionAsync(data, tableName)。保持现有动作类型、启动/扩展路径、UI 调度与使用次数记录；不另建轮盘专用执行器。 |
| SearchWindow.xaml.cs；Shortpad.Mcp / McpActionService | 原有搜索、防抖、MCP 许可/阻断和外部合同不变；不从轮盘绕过 MCP 授权，也不把轮盘专用槽位当作新的 MCP 动作。当前 SEARCH_WINDOW_FLOW_INTEGRATION.md 的用户修改保留。 |

**身份注意事项：** 当前 ButtonData.ButtonID 是按钮表内的行标识，SearchWindow 和 McpActionService 都组合 tableName + ButtonID 定位动作。不能仅用标题、位置或图标。ButtonDatabase 的页删除/重编号会更新 ButtonID，因此这个组合只在同一配置版本中可靠，不能声称是永久不变的跨页动作 GUID。第一版以现有动作 ID + 配置修订号/快照核验保护执行。持久绑定如需跨页重排保持身份，应另外评估稳定 GUID 的兼容迁移，不在本轮引入数据库/协议变化。若行已移动、删除或复用，旧绑定/手势失效并提示重新绑定，不能悄悄执行同号新动作。

## 3. 场景槽位与全局兜底

- 方向枚举固定按顺时针：N=0、NE=1、E=2、SE=3、S=4、SW=5、W=6、NW=7，不能依靠字典枚举顺序或文字名称。
- 全局配置包含八个槽。每个场景按槽覆盖，采用三态：未配置/Inherit → 同方向的全局动作；显式 ActionRef → 该场景动作；显式 Disabled → 空且禁止兜底。已配置但数据失效的引用按禁用处理并在编辑界面提示，不悄悄降级为另一条动作。
- 槽绑定引用现有 (tableName, ButtonID) 及创建/修订指纹；保存时验证所指动作有效。解析场景先采用现有场景优先级，再按槽合并；跨进程索引失败不改写配置。
- 触发时形成小型不可变的八槽快照，包含当前配置 Revision、场景、窗口身份与八位 enabled mask。显示信息可从快照获得，不在低级钩子里读 SQLite。手势中配置刷新、场景切换、屏幕环境变化均取消，避免高亮的动作与实际执行对象不同。
- 释放产生候选后，执行边界再次检查同一 gestureId、Revision、原前台窗口/允许策略，重新查表和 ButtonID，校验记录未移位/复用且 ActionType 有效，然后由 UI/业务协调器只调一次 ActionManager.DoActionAsync。任何检查失败不执行，记录原因。不要依据方向重新推算另一条动作。

## 4. 下一轮先做纯 C# 核心（不含 WPF/SharpHook/Win32）

建议新增 Shortpad/Helpers/Common/RadialMenuHitTest.cs 与 RadialMenuInputStateMachine.cs，及 Shortpad.Tests/RadialMenuHitTestTests.cs、RadialMenuInputStateMachineTests.cs。遵循现有 SDK 默认包含源文件与 InternalsVisibleTo，暂不改 csproj/包依赖。可以独立链接纯源码至临时 .NET 测试工程，避免全量 WPF/COM 构建。

### 4.1 命中算法

使用一致的坐标系：+X 向右、+Y 向下；输入均为 DIP 或统一同一尺度的相对位移。以触发时的鼠标坐标为原点，dx=x-origin.x、dy=y-origin.y。

1. 分量、半径和计算结果需有限；NaN、Infinity 或相减溢出视作无效输入，不能产生候选。使用稳定半径计算（如将较小分量除以较大分量再计算模长），避免平方溢出；原点始终为空。
2. 模长 ≤ 死区半径为中心、无方向。其外用 angle=atan2(dx,-dy) 形成从北轴顺时针的角度；slot=floor(angle/(π/4)+0.5)，对 8 正模归一，得到 N→NW。
3. 扇区宽 45°，恰好落在 22.5° 等边界时统一选顺时针相邻扇区，±180° 跨界连续；单元测试覆盖边界两侧。不要用 angle/45 截断。
4. 初次达到启动阈值才进入已激活状态；激活后在死区和扇区间自由移动（回中心清空高亮、再次出中心可重新选择）。最终**释放点**重新执行命中判断，不能拿过时高亮直接执行。若方向位未启用（有效槽 mask），显示无候选，不默认相邻。

### 4.2 输入状态机接口和时序

- 纯数据：RadialPoint、RadialDirection、Options（死区半径、移动阈值、MaxAgeMs）、GestureToken、LayoutRevision、DirectionMask、Update（Ignored/Tracking/Cancelled/Committed + 当前候选方向）。不可依赖 WPF Point、Windows 句柄、定时器、数据库或外部委托。时间由调用者提供同一个单调时钟（如 Environment.TickCount64），不是 DateTime.Now。
- Begin(anchor, timestampMs, revision, enabledMask)：仅首次合法物理 down 开始，产生递增 token、快照 revision、mask；拒绝重复 down、负时间、非有限坐标、无有效槽。token 不复用，极端整数溢出时拒绝新手势而不是回绕。
- Move(token, point, timestampMs, revision)：先核对 token；不匹配的迟到事件是 Ignored，不影响新手势。匹配但时间倒退、输入非有限、过期达到 MaxAge 或 Revision 改变，返回 Cancelled。否则只更新 Tracking/激活标记、nullable 高亮。
- TryExpire(token, timestampMs, revision)：独立轻量时钟到期检查，无新 move 也能取消；不匹配忽略，未到期保持状态。
- Cancel(token)：Esc、失去原前台、暂停、会话切换、失去捕获等原因统一走同一取消入口。次数无关，清除候选、锁定触发键直到确认其释放；迟到取消只处理对应 token。
- Release(token, point, timestampMs, revision)：只有持有该 token 的真实物理 up 才能结束；已取消手势释放只清除“等待 up”锁存，绝不重新激活。有效手势计算释放点是否越过阈值/死区/已启用方向；条件齐全才返回一次 Committed，并在返回前原子地结束这一代（后续重复 up 或迟到 Move 都 Ignored）。否则 Cancelled。
- 状态区分 Idle、Tracking（含未激活/激活、可无高亮）、CancelledWaitingForRelease。取消后按键自动重复不能开启新手势；若 hook 重建或丢失 up，需要输入路由在确认真实触发键已经 up 后，调用明确的 ResetAfterVerifiedTriggerUp 清除锁存。不是见到任意 up 就重置。
- 业务层消耗一次 Committed token，执行只能异步进入单一队列，不直接在 hook 回调内调用动作。UI 更新需携带 token/Revision，Dispatcher 队列中旧预览不能覆盖新轮盘。核心单线程调用为常态；如接收竞争回调，使用极短同步区保护 token/状态，不执行外部 I/O。

## 5. SharpHook 迁移与唯一同步输入路由（后续阶段）

现有 TaskPoolGlobalHook 将回调分发到线程池，不能依赖其异步回调里设置 SuppressEvent 来阻止前台输入；官方明确要求抑制在原 hook 线程同步完成。也不应同时安装多个 SharpHook IGlobalHook，因为底层共享一个全局回调。项目既有 IsMouseClickOutsideMainWindow 在事件处理中 Dispatcher.Invoke 查询 WPF，也不能原样移到同步低级回调（等待 UI 可能卡住系统输入）。

计划：

1. 先定义统一输入适配器/路由接口，归一化 key/button 的物理上下沿、鼠标物理屏幕坐标、是否 injected、单调时间、捕获 token。给现有逻辑建立事件决策回归测试，包含所有现有唤出设置、长短按、外部点击隐藏、暂停、黑名单、TestButtonHoverState；保持旧行为不变。
2. 迁移实现选择 Windows 原生 P/Invoke 的 WH_KEYBOARD_LL、WH_MOUSE_LL，在专用拥有消息循环的线程各注册一次（逻辑同属一个路由），或者在验证 SharpHook 支持同步抑制的平台上先用单一同步 hook 作为过渡。**不双运行新旧竞争的 hook，不把异步处理结果当同步抑制决策。** 原生实现后再移除 SharpHook 依赖，保留可关闭的新轮盘选项与回滚路径。不要为了轮盘先全局替换旧 hook。
3. 低级回调只做常数时间事件分类、捕获键上下沿配对、纯状态机更新与返回传播决策。nCode<0、非本功能匹配的输入、异常、暂停、黑名单均按原规则传给 CallNextHookEx；只在明确占有独立触发键时抑制该键的 down/重复 down/up 对，必要时处理轮盘活动期间 Esc 的成对事件。普通鼠标移动、点击、非触发键和无关应用输入照常传播。接收模拟/injected 输入默认不触发或提交（不拦截其他程序正常注入事件）。不要阻止系统保留键、尝试越权捕获安全桌面/UAC、全屏游戏特殊输入或改注册表 timeout。
4. 禁止 hook 回调内 Dispatcher.Invoke、SQL、前台路径解析、扩展执行、等待 Task 或长日志；将前台进程/场景/黑名单/UI 几何提前准备为只读快照，如快照无法无阻塞获得则放弃捕获。真正 UI 更新通过 BeginInvoke，频繁 move 合并而下/up/cancel 保序；动作执行出队前复核授权/Revision/token。
5. 安装失败、secure desktop、锁屏、暂停、应用退出、异常或切换实现时，先取消本轮状态，可靠 UnhookWindowsHookEx/释放线程及消息循环。对已接管的键必须监控直到真实 up 或收到可验证的状态恢复，不盲目 SendInput 补按键。轮盘关闭或失效时旧面板仍可使用。不要承诺对所有游戏/管理员窗口同样有效。

## 6. Win32 / DPI / 多屏与视觉层验收

- MSLLHOOKSTRUCT.pt 为 per-monitor-aware 屏幕坐标，可为负。触发时冻结源显示器 DPI、原点和坐标变换；全手势将原始物理屏坐标差用同一 DPI 比例变为逻辑位移（水平/垂直分别处理）。不要将每帧坐标分别按当前显示器 DPI 转换，否则跨屏会突然换方向。DPI/拓扑改变或捕获无法可靠转化则取消。
- WPF 轮盘窗口用不激活的方式显示，不能让刚出现的遮罩被误判为前台失焦。监控实际原前台窗口是否变化，不读或记录用户输入文本。测试左/上副屏、100/125/150/200% 混合 DPI、跨屏、任务栏区域、边缘遮挡。
- 菜单布局以触发锚点为 hit-test 原点。屏幕边缘若必须内移视觉，确保方向扇区仍显式对应原锚点或选择取消此轮；绝不在用户按住过程中偷偷更换锚点。无边缘条件可采用简洁的八扇区、现有高 DPI 矢量图标和主题资源。
- Overlay 仅展示候选，绑定输入和执行不依赖其 Canvas/控件的位置；实现后验证窗口无抢焦点、重复渲染无持续增长、快捷键释放不漏、外部应用输入无误吞。低级回调延迟目标是轻量毫秒级，使用合成事件/测量数据验证，不先宣称性能提升。

## 7. 分段验收、风险与回滚

| 阶段 | 内容 | 可重复验证 |
|---|---|---|
| D0（本次） | 本文设计和约束；不写源码、不运行项目 | 对照现有源码和官方文档；记录未完成项 |
| D1（电脑空闲后） | 纯 RadialMenuHitTest、状态机、新 xUnit 测试 | 八方向、四象限、边界 ±ε、中心恰等、非有限、负坐标、数值溢出、无效阈值、先不激活/激活后回中心、释放无 move、空槽、过期边界、时间倒退、布局 revision 变化、重复按下/up、Esc/失焦后等待真实 up、新 token 拒绝旧 Move/up/Cancel；验证并发重复 Release 至多返回一个 Commit |
| D2 | 唯一输入路由与既有唤出路径回归，轮盘仍默认关闭 | 合成 fake event 源：同步传播、上下沿对称、原 Ctrl/mouse 绑定、暂停/黑名单/测试按钮、注入事件、释放/退出、回调耗时与无 UI 阻塞。旧 SharpHook 只有在独立原生路径通过后才删除。 |
| D3 | 不抢焦点的 WPF 轮盘、场景/全局槽位合并、现有动作执行 | 八槽快照、覆盖/继承/禁用、无效引用、唯一 action ID + revision 复核、焦点/配置更新、负坐标和不同 DPI；对模拟 launcher 验证一次且仅一次执行，不使用真实高副作用动作。 |
| D4 | 可选真实机验收与启用、性能复核 | 用户确认窗口空闲并提供明确触发键；先测试无副作用动作/回滚，实际系统 UAC/高权限/游戏输入另列不支持情况，验证旧面板/托盘/搜索/MCP 不回归，再允许正式使用。 |

**资源纪律：** 本机当前（2026-12-24 21:12）真实空闲物理内存约 1753 MiB，commit headroom 1992 MiB；先写文档。下次先只读测两项，物理或 commit 余量不足 2.5 GiB 仅文档/纯源码；物理至少 3.5 GiB 且 commit 余量至少 4 GiB 后才考虑隔离、单线程、无还原的 .NET 纯测试，监测资源。此轮没有启动构建、全局钩子或正在运行的 Shortpad，D1-D4 均未实现/未验收。

## 8. 依据


- Shortpad 本地 README.md、CONTRACTS.md、App.xaml.cs（TaskPoolGlobalHook）、ProcessSceneIndex.cs、ActionManager.cs、ButtonDatabase.cs、McpActionService.cs 与现有 Shortpad.Tests。
- SharpHook 官方 [Global Hooks](https://sharphook.tolik.io/articles/hooks.html) 与 [HookEventArgs](https://sharphook.tolik.io/api/SharpHook.HookEventArgs.html)：事件抑制必须在原 hook 线程同步处理，TaskPoolGlobalHook 不支持这一模式。
- Microsoft 官方 [LowLevelKeyboardProc](https://learn.microsoft.com/windows/win32/winmsg/lowlevelkeyboardproc)、[LowLevelMouseProc](https://learn.microsoft.com/windows/win32/winmsg/lowlevelmouseproc)、[MSLLHOOKSTRUCT](https://learn.microsoft.com/windows/win32/api/winuser/ns-winuser-msllhookstruct)：同步传播、安装线程消息循环、超时纪律、屏幕坐标与 injected 标记。

## D1 实施记录（2026-12-24）

已独立实现 RadialMenuHitTest 与 RadialMenuInputStateMachine，包含八方向命中、激活阈值、版本和超时检查、取消后等待释放、令牌及单次提交保护。状态更新采用同步方法保护。新增两个 xUnit 测试文件。

使用 .NET SDK 10.0.404、隔离的 net10.0 测试工程、本地 NuGet 缓存及单线程构建验证，23 项通过，0 失败。测试包含并发重复释放。构建出现一条 xUnit2031 分析器建议。测试过程中监测可用内存，未触发停止阈值。

尚未验证完整 WPF 工程、真实输入、DPI、UI、场景快照和动作执行。未修改全局钩子或输入路由，未启动或替换 Shortpad。后续 D2 及以上仍待实施。

## D2–D3 组件记录（2026-12-25）

旧快捷键策略已由原处理器调用，轮盘路由未接管钩子。新增 Views/Radial 展示与 Services/Radial 槽位、指纹和执行复核组件。场景配置持久化、坐标适配和实际钩子接入尚未完成。详见分阶段验收记录。


## 当前接入状态

- 设置 → 基础设置 → 轮盘菜单：默认关闭，可选中键、右键、X1、X2。与主面板触发绑定同一物理键的选项禁用；旧功能键配置仍可读取。分别配置全局八槽与现有进程场景。场景槽支持继承、禁用和动作覆盖。保存使用独立配置文件及版本校验。
- 复用应用唯一的 SharpHook，使用有序事件循环接收轮盘事件，原面板处理器继续在线程池执行。按键不在系统层拦截，可能同时传给前台程序；设置页有提示。带修饰键的触发被拒绝。其他按键、Esc、前台变化、暂停、超时及显示环境变化会取消手势。
- 在释放后按窗口、场景、配置版本、动作记录指纹重新核验，再走现有动作管理器。动作修改或删除后需重新绑定。插件等动作仅由用户主动绑定，执行仍遵守原动作路径。
- 轮盘按起点 DPI 转换物理坐标，显示窗口不主动获取焦点。真实多屏、键盘设备与前台应用快捷键冲突仍需人工验收。
- 设置页提供主题轮盘预览和可筛选动作列表，支持拖放到扇区，也支持键盘选择方向绑定、清空或继承全局。

### 基础设置与动作管理

设置页分为轮盘菜单设置和轮盘动作管理。基础设置提供触发键、尺寸、文字大小及超时。尺寸和文字大小随配置传入实际轮盘。动作管理按场景筛选，支持拖放动作到八个方向，也可使用方向选择与绑定、清空、继承按钮。现有配置缺少尺寸和字体字段时使用 300 和 12 DIP。第二圈、独立配色等高级选项暂不提供。

### 三环轮盘（2026-12-26 接管）

- 编辑态显示三个同心环，每环八个方向，共 24 槽；运行态显示内圈与中圈，进入扩展圈扇区时才显示第三环，返回前两圈隐藏。距离命中、WPF 绘制和设置拖放统一使用 RadialGeometry 的半径边界；越出可显示边界或回到中心不执行。
- 配置格式 2；读取格式 1 时保留原有八个动作到内圈，其他全局槽为空，场景新槽默认继承。读取不会改文件，下次用户保存才写入格式 2，继续版本校验。
- 释放使用实际鼠标事件坐标（而非上一次移动点），看门狗允许真实释放回调有 150ms 的到达宽限，丢失释放只取消；叠层 HWND 设置为不激活、点击穿透，避免轮盘夺走前台身份。原窗口/场景/配置/动作指纹复核及急停保护不放宽。
- 仍需在实际应用中验收物理鼠标触发、右键菜单、副键、不同 DPI 与屏幕边缘。系统级鼠标事件仍未被轮盘同步抑制。

### 轮盘直径与设置样式

默认直径调整为 600 DIP。配置格式 3 在读取旧格式时将原直径乘二一次，保留槽位与场景，读取不改写文件。设置范围为 440–1200 DIP，运行时窗口与命中区域使用相同直径。设置页沿用卡片、滑块、圆角输入框和按钮主题，场景与动作列表使用统一的选中样式。
