# 插件可选契约

## 静态清单

插件可在程序集上声明 `PluginManifestAttribute`，填写 Id、名称、版本、作者、描述和最低宿主 API 版本。见测试插件的 `PluginManifest.cs`。

`PluginManifestReader.Read(path)` 通过 PE 元数据读取清单，不加载程序集。没有清单时返回 null，格式错误时抛出异常。清单仅供预览，宿主加载后仍须以实际模块信息进行身份和版本校验。图标仍由宿主元数据提供。

## 菜单

插件可在实现 `IPluginModule` 的同时实现 `IPluginContextMenu`，并将 `HasContextMenu` 设为 true。宿主在 UI 调度线程调用菜单方法。

- 请求 `menu-items`，响应 `HostResult.MenuItems` 包含 Id、Label 和 Enabled。
- 请求 `menu-invoke`，Payload 为 JSON 字符串形式的菜单项 Id。宿主重新获取菜单并检查该项存在且已启用。
- 每个菜单最多 100 项，Id 最长 128 字符，Label 最长 256 字符。重复 Id 会被拒绝。

协议版本保持 5。主程序在动作右键菜单中提供「插件菜单」，首次点击后通过宿主读取菜单，之后可悬停展开。已运行的插件复用原宿主；未运行时使用临时宿主，不调用 ActivateAsync。关闭菜单时释放临时宿主。执行前复核动作、插件启用状态与文件时间，宿主再次核验菜单项。旧的自定义窗口反射菜单不再使用，插件需实现上述可选契约。
