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
