# Explorer file import

The optional Windows Explorer entry launches Shortpad with `--add-file <absolute path>`. The argument is data only. Import creates an OpenFile action in an explicitly selected empty slot. It never launches, moves or copies the file and grants no MCP permissions.

The existing instance receives requests through a bounded, current-user, session-checked named pipe. Acknowledgement means the selector was queued. The user must choose a slot and confirm. Cancellation, missing files, duplicate names and occupied slots leave the database unchanged. Concurrent requests are rejected while a selector is open. Cold startup uses the same selector.

The optional HKCU static verb appears under Windows 11's legacy “Show more options”. Installation is opt-in and requires no administrator rights. The registered executable path is quoted; re-register after moving Shortpad. Removal deletes only the Shortpad verb. No Explorer restart is required.

A future first-level menu may use [IExplorerCommand with sparse package identity](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/integrate-packaged-app-with-file-explorer). That requires a separate native extension and packaging work. Explorer must never wait for UI or database operations.

## 验收记录

- Visual Studio MSBuild 串行构建通过，使用隔离输出目录。该构建的 Host 复制步骤会覆盖共享输出中的 Platform DLL，测试前已用本次编译的 Platform DLL 恢复隔离输出。
- 文件路径、槽位冲突、同名拒绝、搜索索引失效、模拟注册表所有权与路径变更、WPF 选择器取消及保存均有定向测试。
- 低完整性沙盒无法写入命名管道。使用正常桌面完整性级别的独立双进程探针，验证 Unicode 路径转发、确认、忙碌与缺失文件拒绝。ACL 仅允许当前用户，拒绝网络登录，并校验会话。
- 综合定向测试 37/37 通过，排除沙盒内的管道用例。未启动生产 Shortpad，未修改真实注册表，未实测 Explorer 菜单和完整冷启动。启用入口位于常规设置的资源管理器右键菜单。
