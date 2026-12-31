# 使用指南配图清单

指南内容位于 website/guide-content.js。截图由项目维护者提供后，可放入 website/assets/guide/，并在对应条目中添加图片路径及说明。当前仅面板触发页使用已有截图。

| 指南 ID | 建议截图 |
| --- | --- |
| start | 首次启动及设置入口 |
| panel | 呼出面板及场景切换 |
| trigger | 面板触发设置、按键测试区 |
| action | 空白槽位菜单、动作编辑窗口 |
| files | 打开文件编辑器、管理目标与参数 |
| web | 打开网址编辑器 |
| command | 执行命令编辑器 |
| pages | 动作页管理与浮动按钮菜单 |
| scene | 场景管理与动作页 |
| search | 搜索范围选择与 F1 帮助 |
| radial | 轮盘触发设置与轮盘 |
| radial-actions | 轮盘动作管理、槽位继承 |
| sequence | 组合动作编辑器（需支持该入口的构建） |
| text | 文本片段编辑器（需支持该入口的构建） |
| appearance | 外观尺寸与颜色设置 |
| general | 常规设置 |
| explorer | 资源管理器菜单与槽位选择器 |
| blacklist | 应用黑名单与全屏规则 |
| plugins | 插件索引安装与插件详情 |
| mcp | MCP 连接和客户端配置 |
| permissions | MCP 类型、单动作和外部访问权限 |
| backup | 关于页的备份数据区域 |
| updates | 版本信息与检查更新 |
| logs | 日志筛选与搜索 |
| icons | 图标选择窗口 |
| import | 导入动作菜单 |
| troubleshoot | 触发设置与黑名单 |

截图前遮盖令牌、个人路径和私人窗口内容。

## 源码核对入口

- 设置导航与页面名称：Shortpad/Windows/MainWindows/SettingWindow.xaml.cs、SettingsPageId.cs
- 设置控件：Shortpad/Views/Settings/
- 动作创建与编辑：Shortpad/Windows/Menus/CreateActionMenu.xaml、Shortpad/Windows/AddWindows/AddActionWindow.xaml.cs、Shortpad/Views/Actions/Editors/
- 搜索：docs/design/SEARCH_SCOPE_CONTRACT.md、Shortpad/Windows/MainWindows/SearchWindow.xaml.cs
- 轮盘：Shortpad/Views/Settings/RadialSettingsControl.xaml、Shortpad/Services/Radial/
- 插件与 MCP：Shortpad/Views/Settings/Integration/、docs/architecture/
- 资源管理器：docs/design/EXPLORER_FILE_IMPORT.md

## 指南展示方式

指南首页提供入门入口和按功能浏览。普通说明页以步骤、选项解释和提示为主。

面板、场景与搜索页可展开窗口操作示例。面板触发、外观和轮盘设置页提供按需展开的网页模拟。模拟数据不会写入 Shortpad 配置。真实截图可在有助于识别界面时补充。

设计依据

- [Diátaxis](https://diataxis.fr/)：区分入门教程、任务指导和功能参考。
- [NN/g Progressive Disclosure](https://www.nngroup.com/articles/progressive-disclosure/)：按需呈现次要内容。
- [Carbon Forms](https://www.carbondesignsystem.com/building-blocks/core/patterns/forms)：只在相关时呈现额外输入。
- [Google 图像指南](https://developers.google.com/style/images)：图片应提供文字难以表达的视觉信息。
