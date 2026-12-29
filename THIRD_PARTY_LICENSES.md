# 第三方资源声明

本项目使用了以下第三方图标资源。

---

## Flow Launcher

SearchWindow 的搜索设计和匹配逻辑参考 [Flow Launcher](https://github.com/Flow-Launcher/Flow.Launcher)，采用 MIT 许可。原始许可声明如下。

```text
The MIT License (MIT)

Copyright (c) 2019 Flow-Launcher
Copyright (c) 2015 Wox

Permission is hereby granted, free of charge, to any person obtaining a copy of
this software and associated documentation files (the "Software"), to deal in
the Software without restriction, including without limitation the rights to
use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of
the Software, and to permit persons to whom the Software is furnished to do so,
subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS
FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER
IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN
CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
```

---

## Lucide

部分图标基于 [Lucide](https://lucide.dev) 图标库，采用 ISC 许可。

### 使用的图标与文件对应关系

以下 Lucide 图标已迁移为 `Shortpad.UI/Media/LucideIcons.cs` 中的 WPF 原生矢量 `DrawingImage`（24×24 viewBox、2 单位圆角描边、透明填充，创建后冻结复用）。历史数据库、配置或扩展中保存的旧 PNG 路径由 `Shortpad.UI/Media/LegacyIconMap.cs` 兼容解析到对应的矢量资源。

| 原 PNG 文件（`Shortpad/Resources/Images/` 下） | Lucide 图标名 | WPF 矢量资源 |
| :--- | :--- | :--- |
| `Actions/action_copy.png` | `files` | `LucideIcons.Files` |
| `Actions/action_cut.png` | `scissors` | `LucideIcons.Scissors` |
| `Actions/action_edit.png` | `pencil` | `LucideIcons.Pencil` |
| `Actions/action_import.png` | `file-input` | `LucideIcons.FileInput` |
| `Actions/action_open_file.png` | `file` | `LucideIcons.File` |
| `Actions/action_open_folder.png` | `folder-open` | `LucideIcons.FolderOpen` |
| `Actions/action_open_url.png` | `globe` | `LucideIcons.Globe` |
| `Actions/action_open_web.png` | `link` | `LucideIcons.Link` |
| `Actions/action_paste.png` | `clipboard-paste` | `LucideIcons.ClipboardPaste` |
| `Actions/action_run.png` | `file-play` | `LucideIcons.FilePlay` |
| `Actions/action_load_plugin.png` | `puzzle` | `LucideIcons.Puzzle` |
| `Actions/action_execute_command.png` | `square-terminal` | `LucideIcons.SquareTerminal` |
| `Actions/action_start_app.png` | `app-window` | `LucideIcons.AppWindow` |
| `Actions/paste_text.png` | `clipboard-list` | `LucideIcons.ClipboardList` |
| `Buttons/button_add.png` | `circle-plus` | `LucideIcons.CirclePlus` |
| `Buttons/button_add_scene.png` | `plus` | `LucideIcons.Plus` |
| `Buttons/button_close.png` | `x` | `LucideIcons.X` |
| `Buttons/button_delete_scene.png` | `trash-2` | `LucideIcons.Trash2` |
| `Buttons/button_drag.png` | `move` | `LucideIcons.Move` |
| `Buttons/button_edit_scene.png` | `square-pen` | `LucideIcons.SquarePen` |
| `Buttons/button_float_action.png` | `square-chevron-up` | `LucideIcons.SquareChevronUp` |
| `Buttons/button_float_actionpage.png` | `circle-chevron-up` | `LucideIcons.CircleChevronUp` |
| `Buttons/button_jump_to_pinned.png` | `arrow-up-to-line` | `LucideIcons.ArrowUpToLine` |
| `Buttons/button_more.png` | `ellipsis` | `LucideIcons.Ellipsis` |
| `Buttons/button_search.png` | `search` | `LucideIcons.Search` |
| `Buttons/button_select_local_image.png` | `image` | `LucideIcons.Image` |
| `Menus/icon_info.png` | `info` | `LucideIcons.Info` |
| `Menus/menu_open_panel.png` | `square-arrow-up` | `LucideIcons.SquareArrowUp` |
| `Menus/menu_quit_app.png` | `square-arrow-right-exit` | `LucideIcons.SquareArrowRightExit` |
| `Menus/menu_restart_app.png` | `rotate-cw` | `LucideIcons.RotateCw` |
| `Menus/menu_toggle_theme.png` | `sun-moon` | `LucideIcons.SunMoon` |
| `Scenes/scene_actions.png` | `grip` | `LucideIcons.Grip` |
| `Scenes/scene_common.png` | `layout-grid` | `LucideIcons.LayoutGrid` |
| `Scenes/scene_desktop.png` | `monitor` | `LucideIcons.Monitor` |
| `Scenes/scene_global.png` | `grid-3x3` | `LucideIcons.Grid3x3` |
| `Scenes/scene_locked.png` | `lock-keyhole` | `LucideIcons.LockKeyhole` |
| `Scenes/scene_taskbar.png` | `panel-bottom-dashed` | `LucideIcons.PanelBottomDashed` |
| `Scenes/scene_unlocked.png` | `lock-keyhole-open` | `LucideIcons.LockKeyholeOpen` |
| `Settings/settings_tab_appearance.png` | `shirt` | `LucideIcons.Shirt` |
| `Settings/settings_tab_basic.png` | `sliders-horizontal` | `LucideIcons.SlidersHorizontal` |
| `Settings/settings_tab_blacklist.png` | `ban` | `LucideIcons.Ban` |
| `Settings/settings_tab_main_window.png` | `smartphone` | `LucideIcons.Smartphone` |
| `States/state_pause.png` | `pause` | `LucideIcons.Pause` |
| `States/state_play.png` | `play` | `LucideIcons.Play` |
| `Windows/pick_window.png` | `crosshair` | `LucideIcons.Crosshair` |
| `Windows/window_message.png` | `message-circle-exclamation-point` | `LucideIcons.MessageCircleExclamationPoint` |
| `Windows/window_settings.png` | `settings` | `LucideIcons.Settings` |

### 原生矢量图标

新增界面使用的 Lucide 矢量资源如下，均由 `LucideIcons` 提供。

| Lucide 图标名 | WPF 矢量资源 | 用途 |
| :--- | :--- | :--- |
| `palette` | `LucideIcons.Palette` | 外观设置 |
| `scroll-text` | `LucideIcons.ScrollText` | 日志设置 |
| `file-output` | `LucideIcons.FileOutput` | 导出动作 |
| `fingerprint` | `LucideIcons.Fingerprint` | 复制动作 ID |
| `type` | `LucideIcons.Type` | 复制动作名称 |
| `workflow` | `LucideIcons.Workflow` | 组合动作 |

- 上表图标来自 Lucide 官方 SVG（[lucide-icons/lucide](https://github.com/lucide-icons/lucide/tree/main/icons)），按官方路径转换为 WPF `Geometry`。
- 订住按钮保留自绘造型，SVG 位于 `Shortpad.UI/Media/Icons`，由 `PanelPinIcons` 加载。原 PNG 保留作绘制参考，不再打包；旧路径仍可通过 `LegacyIconMap` 解析。应用状态图标和 WPF 窗口图标保留位图。
- 保留的 Lucide 许可证与 Feather 来源 MIT 许可证如下。

### 版权声明与许可

```text
ISC License

Copyright (c) 2026 Lucide Icons and Contributors

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

---

The following Lucide icons are derived from the Feather project:

airplay, alert-circle, alert-octagon, alert-triangle, aperture, arrow-down-circle, arrow-down-left, arrow-down-right, arrow-down, arrow-left-circle, arrow-left, arrow-right-circle, arrow-right, arrow-up-circle, arrow-up-left, arrow-up-right, arrow-up, at-sign, calendar, cast, check, chevron-down, chevron-left, chevron-right, chevron-up, chevrons-down, chevrons-left, chevrons-right, chevrons-up, circle, clipboard, clock, code, columns, command, compass, corner-down-left, corner-down-right, corner-left-down, corner-left-up, corner-right-down, corner-right-up, corner-up-left, corner-up-right, crosshair, database, divide-circle, divide-square, dollar-sign, download, external-link, feather, frown, hash, headphones, help-circle, info, italic, key, layout, life-buoy, link-2, link, loader, lock, log-in, log-out, maximize, meh, minimize, minimize-2, minus-circle, minus-square, minus, monitor, moon, more-horizontal, more-vertical, move, music, navigation-2, navigation, octagon, pause-circle, percent, plus-circle, plus-square, plus, power, radio, rss, search, server, share, shopping-bag, sidebar, smartphone, smile, square, table-2, tablet, target, terminal, trash-2, trash, triangle, tv, type, upload, x-circle, x-octagon, x-square, x, zoom-in, zoom-out

The MIT License (MIT) (for the icons listed above)

Copyright (c) 2013-present Cole Bemis

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```


---



## Shortpad 应用标识

当前应用标识由四枚圆角按键组成，几何图形由项目内的生成脚本绘制。蓝色运行图标和灰色暂停图标分别为 `app_enabled.png`、`app_disabled.png`。图形源文件为 `Shortpad/icon-source.svg`，生成脚本为 `tools/generate-logo.py`。这些图形未使用 Lucide 或 Gemini 图标素材。

## ToolGood.Words.Pinyin

[ToolGood.Words.Pinyin](https://github.com/toolgood/ToolGood.Words.Pinyin) 3.1.0.3，MIT 许可。

MIT License

Copyright (c) 2020 ToolGood

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## Tomlyn

Shortpad.Mcp 使用 [Tomlyn](https://github.com/xoofx/Tomlyn) 0.19.0 校验 TOML，采用 BSD-2-Clause 许可。许可文本见 [Tomlyn license](https://github.com/xoofx/Tomlyn/blob/main/license.txt)。
