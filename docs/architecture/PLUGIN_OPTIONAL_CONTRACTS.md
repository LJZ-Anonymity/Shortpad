# 插件可选契约

## 静态清单

插件可在程序集上声明 `PluginManifestAttribute`，填写 Id、名称、版本、作者、描述和最低宿主 API 版本。见测试插件的 `PluginManifest.cs`。

`PluginManifestReader.Read(path)` 通过 PE 元数据读取清单，不加载程序集。没有清单时返回 null，格式错误时抛出异常。清单仅供预览，宿主加载后仍须以实际模块信息进行身份和版本校验。图标仍由宿主元数据提供。

## 菜单

插件可在实现 `IPluginModule` 的同时实现 `IPluginContextMenu`，并将 `HasContextMenu` 设为 true。宿主在 UI 调度线程调用菜单方法。

- 请求 `menu-items`，响应 `HostResult.MenuItems` 包含 Id、Label 和 Enabled。
- 请求 `menu-invoke`，Payload 为 JSON 字符串形式的菜单项 Id。宿主重新获取菜单并检查该项存在且已启用。
- 每个菜单最多 100 项，Id 最长 128 字符，Label 最长 256 字符。重复 Id 会被拒绝。

协议版本为 7。主程序在动作右键菜单中提供「插件菜单」，首次点击后通过宿主读取菜单，之后可悬停展开。已运行的插件复用原宿主；未运行时使用临时宿主，不调用 ActivateAsync。关闭菜单时释放临时宿主。执行前复核动作、插件启用状态与文件时间，宿主再次核验菜单项。

## 上下文与子动作

实现 `IPluginInitialization.InitializeAsync` 可在首次读取菜单、调用子动作或启动默认动作前获得宿主上下文。初始化应只保存上下文和准备资源，不能触发默认动作。宿主停止时调用 `DeactivateAsync` 清理。仅需默认动作的旧插件仍可继续使用 `ActivateAsync` 获取上下文。

`IPluginActions` 提供命名子动作。宿主校验动作 ID 和参数长度后调用 `InvokeActionAsync`。依赖上述上下文的插件应声明最低宿主 API 为 7。旧插件若只在 `ActivateAsync` 中保存上下文，需要实现初始化接口才能在未启动时使用菜单。

宿主命令超时不代表操作已取消。主程序会在迟到响应返回前阻止向同一宿主重复提交命令。插件自行启动的后台任务不在此范围内。

## 设置页（协议 8）

可选实现 IPluginSettings；GetSettings 返回标题及最多 32 个字段，每字段含 Id、标签、当前值、默认值及可选说明。类型支持字符串、布尔、小数点不可用的整数、枚举选项。SaveSettingsAsync 必须在插件内原子校验和保存，失败不得破坏已保存配置。不得在读取或保存时执行默认动作；推荐通过 IPluginInitialization 获取数据目录。设置仅在选中支持该契约的插件后显式打开，主程序统一渲染，无需加载插件 WPF 控件。关闭不保存；恢复默认值仅编辑表单，仍需点击保存。未提供接口的旧插件仍可使用原功能。IPC settings-get/settings-save 使用现有宿主，未启动时使用临时宿主。同一路径或相同插件 Id（共享数据目录）的交互会话排斥其它设置、菜单以及普通/已验证动作执行。已验证宿主不通过未固定指纹的临时宿主替代；须先停止，再显式打开本地设置页。超时不代表取消：关闭表单后仍保持交互会话登记，等待迟到响应和临时宿主退出；未确认期间不能重开或重试。应用整体退出仍使用已有有限关闭预算，无法响应的宿主可能被强制终止。重新打开页面确认实际值，不自动重试。

## 命名动作的可选类型参数（宿主 API 8）

旧的三参数 `PluginActionDefinition` 构造函数和字符串 `Argument` 保持兼容。可以通过对象初始化器设置 `Parameter`，声明 Text、Boolean、Integer 或 Choice、是否必填及可选编辑器默认值；整数可声明上下界，Choice 必须给出有限的唯一候选。布尔值用小写 true/false，整数按不依赖区域设置的十进制解析，Choice 区分大小写。空值仅允许非必填参数。默认值仅用于编辑器新选择动作时填充，不会悄悄替换已保存或直接调用的参数。宿主在真正执行前再次验证，不依赖编辑界面的校验。

## 可选动作执行反馈与取消（API 9）

实现 IPluginActionExecution，并为具体动作声明 ExecutionKind=Result（结构化反馈）或 Cancellable（协作式取消）；不声明则保持旧布尔接口。详见 [执行生命周期](PLUGIN_EXECUTION_LIFECYCLE.md)，包括 RequestId、ACK、超时未知和旧协议边界。
