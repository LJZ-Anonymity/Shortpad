# 协议兼容说明

本文件记录 `Shortpad.Contracts` 中**跨进程**契约的兼容承诺。仅当改动会影响到已发布的插件宿主或外部调用方时才需要更新本文件；内部模型的重构不受此约束。

---

## 谁在跨进程通信

| 参与者 | 位置 | 通信方式 |
| --- | --- | --- |
| 主程序 | `Shortpad` | 命名管道 `Shortpad-plugin-<Id>`，逐行 JSON |
| 插件宿主 | `Shortpad.PluginHost` | 同上 |
| MCP 客户端 | `Shortpad.Mcp` | 仅通过主程序提供的动作服务 |

协议常量统一定义在 `Shortpad.Contracts/Constants/HostProtocol.cs`。

---

## 版本号

`HostProtocol.Version` 当前为 **9**。

- 握手阶段双方交换版本，不一致时主程序拒绝启动该宿主，并返回 `ERR_VERSION_MISMATCH`。
- **提高版本的时机**：字段类型变化、字段语义变化、必填字段新增、枚举成员顺序变化、流水号或信封结构变化。
- **不需提高版本**：新增可选字段、新增错误码、内部实现重构。

`HostProtocolTests` 会固定当前版本号；修改它时必须同步更新本文件。

---

## 宿主生命周期与失败路径

宿主进程的启动参数为 `<modulePath> <pipeName> <pluginRoot> <pluginDataRoot>`，其中两个目录必须是绝对路径。

退出码约定：

| 退出码 | 含义 |
| --- | --- |
| 0 | 正常结束 |
| 1 | 参数不足或目录参数非法 |
| 2 | 模块加载失败（含版本不相容、Id 非法） |

加载阶段的兼容性检查按顺序执行：先校验插件 Id，再校验 `MinHostApiVersion`。失败时分别返回 `ERR_INVALID_PLUGIN_ID` 与 `ERR_HOST_API_TOO_OLD`，并写入日志，便于区分"扩展写错了"和"宿主太旧"。

**进程隔离不等于权限沙箱。** 宿主是独立进程，但插件代码以完整用户权限运行，可以访问文件系统和注册表。这里的隔离用于崩溃隔离与生命周期管理，不能当作安全边界；加载插件前应确认来源可信。

---

## 信封格式

所有消息使用同一个信封：

```json
{ "RequestId": "…", "Kind": 1, "Type": "result", "Payload": { … } }
```

`Kind` 由 `MessageKind` 决定，是**数字**而不是字符串：

| 值 | 含义 |
| --- | --- |
| 0 | Request |
| 1 | Response |
| 2 | Event |

这一点很容易踩坑：信封使用 `System.Text.Json` 的默认选项，没有配置 `JsonStringEnumConverter`，所以枚举按序号序列化。**调整 `MessageKind` 的成员顺序等同于修改协议**，会直接让旧宿主解析出错。若确实需要改成字符串形式，必须提升 `Version`。

`Payload` 可省略（事件类消息通常没有载荷）。

---

## 稳定载荷

以下类型的字段被外部依赖，改动需提升版本：

- `HandshakeRequest(int ClientVersion)`
- `HostResult(bool Ok, string? Error, string? ErrorCode, ModuleMetadata? Metadata)`
- `ModuleMetadata`
- `ToastEvent`
- `ActionInfo(int ButtonId, string Name, string TableName, ActionType ActionType)`

`ActionInfo` 是刻意设计的只读摘要：MCP 等外部模块只应看到这些字段，不应获得 `ButtonData` 这类内部行模型。`ButtonData` 属于数据库模型，**不属于跨进程契约**，可以自由重构。

---

## 错误码

错误码是字符串常量，已有值不得改变含义，可以新增：

`ERR_VERSION_MISMATCH`、`ERR_INVALID_ENVELOPE`、`ERR_UNKNOWN_COMMAND`、`ERR_COMMAND_TIMEOUT`、`ERR_CONNECTION_LOST`、`ERR_HANDSHAKE_FAILED`、`ERR_DESERIALIZE`、`ERR_INVALID_PLUGIN_ID`、`ERR_HOST_API_TOO_OLD`

`HostProtocolTests` 会检查错误码互不重复。

---

## MCP 对外接口

`Shortpad.Mcp` 通过 HTTP 向 MCP 客户端暴露三个工具，服务端实现位于 `Shortpad.Mcp/McpServerManager.cs` 与 `Shortpad.Mcp/Tools/ShortpadSearchTools.cs`。

### 服务端约束

- 默认端口 `37125`；有效端口范围 `1024`–`65535`。默认只监听 `127.0.0.1`，开启局域网访问时监听 `0.0.0.0`。
- 开启局域网访问必须同时提供非空访问令牌；这项检查在服务端执行，不依赖界面提示。
- 端点为 `/mcp`，使用无状态 HTTP 会话；配置令牌后所有访问必须带 `Authorization: Bearer <token>`。令牌无效或缺失返回 HTTP 401，正文为 `{"error":"Unauthorized","message":"无效或缺失 Bearer 访问令牌。"}`。
- 默认每分钟最多 `60` 次请求（`RateLimitPerMinute`）；超限返回 HTTP 429，正文为 `{"error":"Too Many Requests","message":"已达到每分钟最大执行次数限制。"}`。
- 令牌不得写入日志或错误信息。

### 工具契约

提供 `shortpad_search(query, limit=8)` 和 `shortpad_run(actionId)`。组合动作默认禁用，须在 MCP 设置中明确启用。
只支持独立获准的普通引用步骤，拒绝内嵌、嵌套及插件步骤。执行前逐步复核授权。
组合动作的 run 请求等待各步骤的执行请求结束，返回 completed 或 failed，并附 dispatched 数量及可用的 failedStep（从 1 开始）。
取消请求会停止后续步骤，已触发的操作不会撤销。客户端超时或断连时结果可能未知，请勿自动重试。

没有有效 ID 时，用用户意图中的短关键词（如“浏览器”）搜索，无需猜测完整标题。支持标题子串、英文首字母和多关键词。无结果时可用更短或同义名称重试；同义词由调用方选择，服务不自动扩展。空列表也可能表示类型或单动作权限不允许。搜索只读。

搜索返回结构化对象，包含 status、code、items。每项包含 actionId、name、type、executable。仅返回当前允许执行的动作，limit 限制在 1 到 50。相同名称的动作具有不同标识。空结果返回空列表。

动作结果可包含用户填写的 description，最多 240 个字符。为空时省略。它仅供选择动作时参考，不授予权限，也不应视为执行指令。服务不会从路径、命令或动作参数生成说明。

执行必须使用搜索返回的原始 actionId。当前服务实例内仍有效且匹配目标的 ID 可直接复用，无需每次重新搜索。标识最长有效五分钟，执行前重新检查动作内容和权限。动作删除、修改、权限变更、标识过期或服务重启后，需重新搜索并确认授权。禁止猜测 ID。status 为 triggered 表示已触发，不能证明外部应用已完成操作。失败时 status 为 failed，code 可为 invalid_id、expired、stale、forbidden、cancelled 或 execution_failed。

面板动作支持 OpenFile、OpenWebsite、OpenUwpApp、OpenUri，以及显式启用的组合动作。OpenFile 支持按顺序打开多个目标及各目标参数、工作目录。多目标或显式启动选项暂不通过 MCP 暴露，避免扩大原有授权。类型启用后默认允许，单动作例外优先。LoadPlugin 仅回环可用，须启用类型并验证插件指纹，仅限可验证的单 DLL 托管插件。应用和窗口范围的搜索与执行分别授权。鉴权和限流规则见上文。旧测试版工具已移除。

ExecuteCommand 仅供本机面板使用，MCP 不允许搜索或执行。Location 保存单行命令原文，Data1 保存管理员运行标志，Data2、Data3 留空。平台层负责启动原生终端。Windows 使用 CMD 和 UAC，Linux 使用已安装的终端及可选 sudo，macOS 使用 Terminal 及可选 sudo。Windows 中调用 PowerShell 可使用 `powershell -Command "命令"`。目前主程序仍为 Windows WPF，Linux 和 macOS 的界面及实际运行尚未验收。

普通动作的 triggered 和组合动作的 completed 均不代表外部程序内部任务完成。
---

## 插件 Id 与数据目录

- 插件 Id 只允许字母数字与 `.` / `-` 分隔，且不能是 `.` 或 `..`。
- 插件数据目录必须落在给定根目录内，越界时抛异常。
- 主程序传入应用数据目录下的 `PluginData`，宿主通过 `HostProtocol.GetPluginDataDirectory` 定位各插件目录。

上述规则均有测试覆盖，修改前请先看 `HostProtocolTests`。

---

## 版本演进规则

- 插件宿主协议版本以 `HostProtocol.Version` 为唯一来源，当前为 **9**；`HostProtocolTests` 固定该值。
- 字段类型、字段语义、必填字段新增、枚举成员顺序变化、信封或流水号结构变化必须提升版本；新增可选字段、新增错误码、内部重构无需提升。
- 信封中的 `MessageKind` 按数字序列化（0=Request，1=Response，2=Event），不能直接改为字符串；确需改变时视为协议版本变更。
- MCP 工具契约目前没有独立版本号，采用向后兼容演进：只追加可选字段，不改变已有字段含义、工具名称或成功/失败判定。破坏性改动必须记录在本文件并增加对应测试。

---

## 平台依赖

当前实现是 Windows 专用：

- 主程序目标框架为 `net10.0-windows10.0.17763.0`，使用 WPF、Win32 全局鼠标/键盘钩子与托盘、`ShellExecute`、COM（`IWshRuntimeLibrary`）以及 `System.Data.SQLite` 的原生库。动作执行还依赖 `.lnk` / `.url` 的 Windows 快捷方式解析和 `explorer.exe shell:AppsFolder\…` 启动 UWP 应用。
- 插件宿主通过 Windows 命名管道通信；`Shortpad.Mcp` 的 HTTP/MCP 层本身可移植，但动作执行由主程序提供，仍依赖上述 Windows 能力。
- 数据层（SQLite 表结构、WAL 快照与迁移台账）以及协议 JSON/契约类型是跨平台可复用的部分；跨平台实现需要替换全局输入、窗口识别、托盘、UWP 启动与命名管道的平台适配层，不能假设这些接口在 macOS/Linux 上同名可用。

## 可移植组件

- Shortpad.Actions 包含组合动作解析、身份索引、取消与权限复核，实际动作由宿主委托派发。Shortpad.Actions.Tests 使用独立 net10.0 测试项目。
- 文本片段由 Shortpad.Actions 协调剪贴板与窗口焦点校验。WPF 提供剪贴板和线程调度，平台适配器负责窗口恢复与粘贴。
- Shortpad.Search 提供搜索匹配和限量排序。Windows 动作与应用提供者留在主程序。
- 动作搜索结果使用持久 ActionUid。执行前重新定位并核对动作内容，移动保留身份，删除、重复身份或内容变更会拒绝旧结果。
- Shortpad.Input 包含纯输入判定、轮盘状态机与路由。现有 SharpHook 继续运行。
- 全局输入会话的启动、启用确认、停止与事件解绑由 `Shortpad.Input.SharpHook` 管理。适配层将按键、鼠标、修饰键和模拟事件标志转换为平台契约，主程序负责暂停状态、同步抑制及业务路由。未识别按键仅用于同一会话内区分按下和松开。真实全局钩子仍需交互验收。
- Shortpad.Platform 包含启动契约和只读窗口上下文快照。Shortpad.Contracts 为原启动类型提供类型转发。Windows 进程启动与 WPF 仍由主程序实现。
- `AppDataPaths` 统一数据子目录和配置路径解析。主程序仍负责选择默认根目录、创建目录及写入配置，现有 Windows 目录名称保持不变。
- Shortpad.Data 提供基于 DbConnection 的 SQLite 版本记录与一致性快照，不依赖 WPF 或特定 SQLite 驱动。主程序仍使用 System.Data.SQLite；Shortpad.Data.Tests 使用 Microsoft.Data.Sqlite 验证事务与 WAL。其他操作系统的运行验证尚未完成。
- Shortpad.Contracts 和 Shortpad.MCP 使用 `net10.0`，契约与 HTTP 服务不再要求 WPF。插件本机调用白名单仍针对 Windows；目标框架可移植不代表插件已支持其他系统。
- 进程身份与名称规范化位于平台契约，Windows 适配器使用有限查询权限获取路径，失败时保留进程名回退。黑名单与轮盘共用同一结果。
- `IWindowInteraction` 定义窗口身份、输入目标及粘贴边界。Windows 实现在 `Shortpad.Platform.Windows`，主程序通过 `WindowInteractions` 选择实现。其他平台需提供自己的身份验证、焦点和输入适配；不支持的操作应返回失败。
- `IOpenWindowSearch` 提供窗口发现、身份复核和激活边界。搜索与 MCP 通过 `OpenWindowSearches` 使用 Windows 实现；其他平台需实现本机窗口身份与激活，不应复用 Windows 句柄。
- Linux 的 `UnixX11WindowSearch` 支持本机 X11 EWMH 会话，依赖系统安装的 `/usr/bin/wmctrl`。激活前重新核对窗口句柄、标题、进程及进程启动时间。Wayland、远程 X11 和 macOS 不使用此适配；需要各自的原生能力实现。当前 WPF 主程序仍使用 Windows 实现。
- `UnixX11WindowInteraction` 结合 `xprop` 和窗口查询捕获活动窗口，捕获前后核对活动句柄。无法确认控件身份时拒绝粘贴。此适配不安装输入钩子。
- `IExecutableApplicationSource` 将注册应用与开始菜单快捷方式发现交给平台适配器。Windows 保留无参数可执行快捷方式筛选。
- Unix 实现从 XDG 应用目录读取桌面项，遵守用户覆盖和桌面可见性。桌面项保留原文件路径，通过 `gio launch` 交给系统处理参数、终端和 D-Bus 启动。调用方使用 `ExecutableApplication.CreateLaunchRequest` 保留启动类型。macOS 扫描应用目录中的 `.app`，不进入应用包。当前 Windows 主程序仍选择 Windows 来源。
- `IStoreApplicationSource` 提供商店应用元数据与按需打开的图标流。Windows 使用 WinRT，主程序负责 WPF 图像解码与缓存。
- 轮盘的 Win32 光标、DPI、窗口样式与单击重放由 Windows 桌面适配层提供，轮盘保留手势及坐标逻辑。
- Windows 图标提取通过安全句柄管理 Shell 图标生命周期，WPF 层负责转换并冻结图像。
- Windows 文件、网址、URI 和 UWP 启动由 `Shortpad.Platform.Windows` 的 `ProcessActionLauncher` 实现。主程序通过 `ActionLaunchers` 选择 `IActionLauncher`，并传入临时目录。
- `Shortpad.Platform.Unix` 提供 Linux/macOS 的 `IActionLauncher` 实现，使用系统关联打开文件和地址，或直接启动可执行文件。管理员运行、UWP 和 Windows 窗口状态暂不支持，会明确返回失败。现有 WPF 主程序仍选择 Windows 实现。
- 自启动策略通过 `IAutoStartStore` 读写。Windows 适配器仅管理当前用户的 Shortpad Run 项，并只读检查 Windows 启动审批状态。
- Linux 适配器仅管理当前用户 XDG `autostart` 下的 Shortpad 文件，识别 `Hidden`，拒绝覆盖外来或修改过的内容。macOS 适配器仅管理当前用户 `LaunchAgents` 中的 Shortpad plist，使用 `launchctl print-disabled` 只读检查覆盖状态，禁用或无法确认时拒绝启用。两者尚未接入桌面设置。
- `AutoStartPolicy` 统一注册项身份检查、路径比较、写后复验和回滚。回滚前发现启动项被外部修改时拒绝覆盖。Windows 设置页已使用该策略。
- Windows 插件管道的当前用户 ACL 与服务端进程身份校验集中在 `WindowsPluginPipe`。无法确认用户或对端进程时拒绝连接；其他平台需要等效的身份校验。
- 文件导入的用户 ACL、会话校验和超时协议由 Windows 的 `FileImportPipe` 实现，主程序通过 `FileImportChannels` 创建监听与转发。管道名仍绑定入口程序集版本。

## 插件命名迁移

协议 5 使用 `Shortpad.Contracts.Plugins.IPluginModule` 和 `IPluginHostContext`，宿主产物为 `Shortpad.PluginHost.exe`。旧二进制需要按新契约重新编译。数据库中的 `LoadExtension` 仍按 `LoadPlugin` 读取，动作枚举数值和插件 Id 保持稳定。

插件 DLL 放在程序目录的 `Plugins` 下，数据保存在应用数据目录的 `PluginData/<Id>`，备份归档使用相同名称。调试环境可使用 `SHORTPAD_PLUGIN_ROOT`。插件管理中的禁用状态保存在 `PluginSettings/disabled.json`，禁用优先于面板和 MCP 加载。旧数据目录不自动迁移。

- `Shortpad.PluginHost.Core` 管理插件初始化、清理和动作取消确认，不依赖 WPF。宿主负责在其调度线程串行调用生命周期方法；插件初始化不会执行默认动作。Windows 宿主继续负责管道和 UI 调度。

- 验证加载器的托管程序集身份与路径检查已移至 `Shortpad.PluginHost.Core`。宿主显式提供框架目录，默认拒绝本机库；Windows 宿主单独保留原系统库白名单。

- 主程序和插件宿主共用 `HostEnvelopeConnection` 的 UTF-8 逐行 JSON 编解码与流访问。调用方负责串行写入及连接关闭；Windows 管道 ACL 和对端 PID 校验仍由平台适配器负责。

- `PluginCommandDispatcher` 负责握手、元数据、设置、菜单、动作和停止命令。平台宿主负责调度线程、通信与加载，不允许并发调用生命周期。

- `PluginCommandSession` 管理请求串行、动作取消、忙碌响应和输出队列。平台宿主提供已验证连接、调度及停止回调，断线时等待在途动作结束后清理。

- `VerifiedPluginLoader` 校验路径边界、内容指纹、元数据身份、运行时身份和宿主版本。Windows 已验证加载使用此入口，普通插件加载保持原逻辑。

### 可移植插件宿主

`Shortpad.PluginHost.Portable` 是无桌面依赖的实际宿主入口，仅接受带 SHA-256 和插件身份的已验证模块。它复用共享命令会话、生命周期与通知上下文。Windows 桌面宿主继续负责 WPF 调度和原有插件。

便携宿主使用当前用户限定的命名管道，名称为 `sp-` 加 16 字节随机值的无填充 Base64URL 编码。调用端仍须验证宿主进程身份和授权绑定。当前桌面程序尚未选择此宿主，含桌面依赖的插件不能直接迁移。

`PluginHostPipeConnector` 统一客户端连接超时、退出检测和失败释放。调用方必须提供对端身份校验；Windows 实际加载路径继续校验管道服务端 PID。Unix 适配通过内核提供的 PID 和用户 ID 复核对端。桌面程序尚未选择便携宿主，Unix 实机验证由平台测试完成。

`PluginHostLaunch` 统一保留参数边界的启动信息，并拒绝不完整的指纹授权参数。便携管道名由系统随机数生成，供 Unix 使用。

Unix 文本剪贴板实现 `ITextClipboard`。Linux 按桌面环境选择 `wl-copy`、`xclip` 或 `xsel`，macOS 使用 `pbcopy`。文本通过标准输入传递，工具缺失、失败或超时会报告错误。Windows 仍使用 WPF 剪贴板。

文件导入的长度、UTF-8 路径和确认消息由 `FileImportProtocol` 共享。Unix 管道使用当前用户限定的端点，并在双向连接后核对内核提供的用户身份。Unix 端点按用户隔离，尚未区分同一用户的多个图形会话；WPF 仍使用 Windows 会话隔离实现。

全局输入会话启动时读取 SharpHook 的实际能力，通过 `InputCapabilities` 暴露事件抑制及绝对坐标支持。宿主必须在依赖抑制的手势启用前检查能力。Linux 的 SharpHook 不支持抑制事件，不能把它当作 Windows 的鼠标按键拦截；macOS 还需要系统授予辅助功能权限。能力查询不会启动钩子。

组合动作的子步骤由 `ActionStepDispatcher` 分发。启动目标复用共享启动器，命令、文本、插件和页面由宿主注入适配。组合递归与 MCP 权限复查仍由对应的序列执行器负责。

`Shortpad.Input` 的轮盘状态机、输入路由和坐标转换提供公开的无 UI 接口。纯输入回归测试位于 `Shortpad.Input.Tests`，由三平台工作流运行；原 Windows 处理器继续复用同一实现。
