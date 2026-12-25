# 真实窗口验收记录（2026-12-25）

## 构建与隔离

- 从工作树 fd7ad8f 串行生成独立 Debug 输出，使用 /m:1、关闭共享编译和分析器。构建成功，最低可用物理内存 3.30 GiB，未触及 3 GiB 停止线。存在既有 NETSDK1206 警告。
- 独立输出位于 E:\Program\Quicker\.shortpad-live-verify\out。Shortpad.deps.json 包含 Search、Input、Platform 和拼音依赖。主程序集与本轮 obj 输出 SHA256 一致。共享输出目录中曾有旧 Contracts 副本，测试前已用本轮 obj 版本覆盖隔离副本。
- 使用临时 SQLite 数据、隐藏且不激活的真实 WPF 窗口、回环随机端口与模拟动作派发。未执行真实动作，未操作微信或外部客户端。

## 结果

- 搜索窗口拼音 csjsb 命中临时库中的“测试记事本”，旧结果立即清除且未重新出现。最终一次从连续改词到结果出现约 475 ms，包含旧查询和调度耗时，符合存在防抖等待的检查，不能据此认定精确 100 ms。
- 设置页可导航至外观和 MCP，亮暗主题背景实测为 #FFF7F7F7 和 #FF202020。未做人眼视觉、缩放及真实键鼠验收。
- MCP 真实回环握手发现两个工具，无令牌请求被拒绝；未授权动作不出现在搜索中，撤销后执行返回 forbidden，模拟派发次数为 0。
- **失败**：WPF 合成文本组合仍活动时注入 Enter，Bing 回调触发 1 次，动作回调 0 次。实际系统 IME 行为尚未人工验证。需要在搜索框跟踪文本组合并阻止组合期间的 Enter，再复验。
- 轮盘未启用，真实全局输入、跨屏及真实旧库升级未验收。暂不建议切换生产 Debug。

## 测试宿主修正

首次测试宿主实例化 Shortpad.App 后，WPF 自动触发了启动回调，隔离日志显示启动初始化完成，代码会尝试安装钩子。已停止该次测试进程，后续改用基础 WPF Application，未调用 Shortpad 的启动回调。首次尝试无法确认钩子实际注册状态。隔离数据根目录为测试目录，没有执行真实动作。后续窗口与回环测试正常完成；测试宿主显式退出。
PASS isolated data root
Search elapsed ms 475
PASS real window debounce delay
PASS pinyin result from temporary SQLite
PASS old results cleared immediately
PASS old results not republished
Synthetic composition Enter Bing callbacks 1, action callbacks 0
FAIL synthetic composition Enter does not trigger
PASS settings navigation to appearance
Theme light background #FFF7F7F7
PASS theme rendered False
Theme dark background #FF202020
PASS theme rendered True
PASS settings navigation to MCP
PASS MCP unauthenticated rejected
PASS MCP real handshake and tools
PASS ungranted action hidden
PASS revoked action blocked without dispatch
RESULT failures=1

## IME 修复复验

搜索框跟踪文本组合的开始、更新和完成，组合期间不触发 Bing Enter，保留输入法处理按键的机会。失去键盘焦点时清理组合状态。

串行构建成功，最低可用内存 4.34 GiB。13 项搜索定向测试通过。独立 WPF 窗口再次验证合成组合期间 Enter 的 Bing 回调为 0，搜索、设置及 MCP 回环检查通过。真实系统输入法仍需人工验收。隔离输出保留在 .shortpad-live-verify/out，生产 Debug 未替换。
