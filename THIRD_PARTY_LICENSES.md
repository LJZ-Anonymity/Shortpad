# 第三方资源声明

本项目使用了以下第三方图标资源。

---

## Lucide

部分图标基于 [Lucide](https://lucide.dev) 图标库，采用 ISC 许可。

### 使用的图标与文件对应关系

| 项目中的文件 | Lucide 图标名 |
| :--- | :--- |
| `action_copy.png` | `files` |
| `action_cut.png` | `scissors` |
| `action_edit.png` | `pencil` |
| `action_import.png` | `file-input` |
| `action_open_file.png` | `file` |
| `action_open_folder.png` | `folder-open` |
| `action_open_url.png` | `globe` |
| `action_open_web.png` | `link` |
| `action_paste.png` | `clipboard-paste` |
| `action_run.png` | `file-play` |
| `action_start_app.png` | `app-window` |
| `paste_text.png` | `clipboard-list` |
| `button_add.png` | `circle-plus` |
| `button_add_scene.png` | `plus` |
| `button_close.png` | `x` |
| `button_delete_scene.png` | `trash-2` |
| `button_drag.png` | `move` |
| `button_edit_scene.png` | `square-pen` |
| `button_float_action.png` | `square-chevron-up` |
| `button_float_actionpage.png` | `circle-chevron-up` |
| `button_jump_to_pinned.png` | `arrow-up-to-line` |
| `button_more.png` | `ellipsis` |
| `button_search.png` | `search` |
| `button_select_local_image.png` | `image` |
| `icon_info.png` | `info` |
| `menu_open_panel.png` | `square-arrow-up` |
| `menu_quit_app.png` | `square-arrow-right-exit` |
| `menu_restart_app.png` | `rotate-cw` |
| `menu_toggle_theme.png` | `sun-moon` |
| `pick_window.png` | `crosshair` |
| `scene_actions.png` | `grip` |
| `scene_common.png` | `layout-grid` |
| `scene_desktop.png` | `monitor` |
| `scene_global.png` | `grid-3x3` |
| `scene_locked.png` | `lock-keyhole` |
| `scene_taskbar.png` | `panel-bottom-dashed` |
| `scene_unlocked.png` | `lock-keyhole-open` |
| `settings_tab_appearance.png`| `shirt` |
| `settings_tab_basic.png` | `sliders-horizontal` |
| `settings_tab_blacklist.png` | `ban` |
| `settings_tab_main_window.png` | `smartphone` |
| `state_pause.png` | `pause` |
| `state_play.png` | `play` |
| `window_message.png` | `message-circle-exclamation-point` |
| `window_settings.png` | `settings` |

以上 45 个 Lucide 图标均有官方 SVG 源文件，可转换为 WPF 矢量资源；`trash-2` 在当前 Lucide 主分支已不再提供，必要时从仍含该图标的旧版本获取。其余 4 个 PNG 不属于 Lucide：`app_enabled.png`、`app_disabled.png` 为 AI 生成，`button_pin_to_desktop.png`、`button_unpin_from_desktop.png` 为自制，均无现成第三方 SVG。


### 原生矢量图标（2026-12-23）

以下四种常用按钮已根据 Lucide 官方 SVG 路径转换为 WPF 原生 `DrawingImage`（24×24 viewBox、2 单位圆角描边、透明填充），复用冻结对象并保留 `IconImage` 的主题着色能力；不引入 SVG 运行时或新依赖。旧 PNG 文件保留用于历史用户动作、配置与兼容。

| 原 PNG | WPF 矢量资源 | 官方 SVG 与 blob SHA |
| --- | --- | --- |
| `button_add_scene.png` | `LucideIcons.Plus` | [plus](https://github.com/lucide-icons/lucide/blob/main/icons/plus.svg) `41f92bb93eb6626368d71c9884127bbcf7d3ccdf` |
| `button_search.png` | `LucideIcons.Search` | [search](https://github.com/lucide-icons/lucide/blob/main/icons/search.svg) `03e442a5440cff92c219fe3a3c1f2b0788d30701` |
| `button_more.png` | `LucideIcons.Ellipsis` | [ellipsis](https://github.com/lucide-icons/lucide/blob/main/icons/ellipsis.svg) `68456c39be516d1d14aee329ca3b0056ba84d3c5` |
| `button_close.png` | `LucideIcons.X` | [x](https://github.com/lucide-icons/lucide/blob/main/icons/x.svg) `e31794349d3eecea1b3ae8e974b68bb8f4becda7` |

上述原始 SVG 与转换后的路径仍适用下述 ISC / Feather MIT 许可；保留完整版权与许可声明。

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



## AI 生成图标

以下图标由 Google Gemini 生成，并经过后期处理。使用前已核对 Gemini 服务条款，相关内容以 Google 的条款为准。

- `app_enabled.png`
- `app_disabled.png`

## 自制图标

以下图标为自行绘制，无需第三方许可：

- `button_pin_to_desktop.png`
- `button_unpin_from_desktop.png`
