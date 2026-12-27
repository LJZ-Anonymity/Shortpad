# 更新检查与发布记录

Shortpad 默认在启动完成后异步检查 GitHub 正式发布版本。用户可在「关于 Shortpad」关闭自动检查，手动检查仍可使用。偏好保存在当前数据根目录的 `update-preferences.json`，目前不随配置归档导出。

检查使用公开仓库的 Releases latest 接口，无需用户令牌。只比较数字版本号，支持可选的 v 前缀。草稿、预发行和无法解析的标签不会提示更新。检查失败不会影响应用启动。发现新版本时，主面板更多菜单显示绿色标记，菜单入口打开更新历史和发布页面。Shortpad 不下载或覆盖程序文件。

发布时同步更新项目的 FileVersion、AssemblyVersion 和 `VersionInfo.json`。新条目放在最前，只有该条目的 IsLatest 为 true。确认发布日期后填写 ReleaseDate。将相同版本号用作 GitHub Release 标签并发布正式版本。旧版本记录保留。
