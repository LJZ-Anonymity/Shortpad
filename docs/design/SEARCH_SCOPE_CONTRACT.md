# Search scopes and responsiveness contract

Default input searches Shortpad actions. `#` or `/app` searches installed applications on demand. `@` or `/win` searches currently open top-level windows by title or process name. `*` remains a window alias. A standalone `/` lists available scopes for arrow-key and Enter selection. Full-width leading symbols are accepted. Escape a literal prefix with a backslash. URLs and explicit web search remain available for ordinary input.

Hold F1 to show the in-window help overlay, release to hide it. Deactivation, focus leaving the window and close clear the overlay. IME composition retains control of its keys. Escape dismisses the scope picker or closes the search window.

The action index loads in the background and is invalidated after committed action changes. Warm action queries bypass the 100ms cold/provider debounce. Cancellation and generation checks discard stale results; old buttons are disabled pending a new result. Window activation checks handle, process ID and title. Application icons are carried from the application index, with a generic fallback when unavailable. Configuration restore occurs at restart, rebuilding the index.

Target hot input-to-first-result p95 below 30ms. Measure at least 30 cold and warm samples in an isolated WPF window before claiming the target.

## 隔离窗口验收

2026-12-25 使用临时 SQLite 与 WPF 窗口测量输入到结果出现。冷查询 30 次 p95 为 135.0ms，热查询 30 次 p95 为 16.0ms。数据仅代表该隔离样本，未验证生产动作库规模与真实系统应用图标覆盖。搜索、协调器和窗口定向测试 30/30 通过。
