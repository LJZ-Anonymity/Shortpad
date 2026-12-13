# 协议兼容说明

本文件记录 `Shortpad.Contracts` 中**跨进程**契约的兼容承诺。仅当改动会影响到已发布的扩展宿主或外部调用方时才需要更新本文件；内部模型的重构不受此约束。

---

## 谁在跨进程通信

| 参与者 | 位置 | 通信方式 |
| --- | --- | --- |
| 主程序 | `Shortpad` | 命名管道 `Shortpad-ext-<Id>`，逐行 JSON |
| 扩展宿主 | `ExtensionHost` | 同上 |
| MCP 客户端 | `Shortpad.Mcp` | 仅通过主程序提供的动作服务 |

协议常量统一定义在 `Shortpad.Contracts/Constants/HostProtocol.cs`。

---

## 版本号

`HostProtocol.Version` 当前为 **4**。

- 握手阶段双方交换版本，不一致时主程序拒绝启动该宿主，并返回 `ERR_VERSION_MISMATCH`。
- **提高版本的时机**：字段类型变化、字段语义变化、必填字段新增、枚举成员顺序变化、流水号或信封结构变化。
- **不需提高版本**：新增可选字段、新增错误码、内部实现重构。

`HostProtocolTests` 会固定当前版本号；修改它时必须同步更新本文件。

---

## 宿主生命周期与失败路径

宿主进程的启动参数为 `<modulePath> <pipeName> <extensionRoot> <extensionDataRoot>`，其中两个目录必须是绝对路径。

退出码约定：

| 退出码 | 含义 |
| --- | --- |
| 0 | 正常结束 |
| 1 | 参数不足或目录参数非法 |
| 2 | 模块加载失败（含版本不相容、Id 非法） |

加载阶段的兼容性检查按顺序执行：先校验扩展 Id，再校验 `MinHostApiVersion`。失败时分别返回 `ERR_INVALID_EXTENSION_ID` 与 `ERR_HOST_API_TOO_OLD`，并写入日志，便于区分"扩展写错了"和"宿主太旧"。

**进程隔离不等于权限沙箱。** 宿主是独立进程，但扩展代码以完整用户权限运行，可以访问文件系统和注册表。这里的隔离用于崩溃隔离与生命周期管理，不能当作安全边界；加载扩展前应确认来源可信。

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

`ERR_VERSION_MISMATCH`、`ERR_INVALID_ENVELOPE`、`ERR_UNKNOWN_COMMAND`、`ERR_COMMAND_TIMEOUT`、`ERR_CONNECTION_LOST`、`ERR_HANDSHAKE_FAILED`、`ERR_DESERIALIZE`、`ERR_INVALID_EXTENSION_ID`、`ERR_HOST_API_TOO_OLD`

`HostProtocolTests` 会检查错误码互不重复。

---

## 扩展 Id 与数据目录

- 扩展 Id 只允许字母数字与 `.` / `-` 分隔，且不能是 `.` 或 `..`。
- 扩展数据目录必须落在给定根目录内，越界时抛异常而不是静默降级。
- 路径约定：`Local` 用于数据库/缓存，`Roaming` 用于配置 JSON，两端都通过 `HostProtocol.GetExtensionDataDirectory` 计算，避免各写一份。

上述规则均有测试覆盖，修改前请先看 `HostProtocolTests`。
