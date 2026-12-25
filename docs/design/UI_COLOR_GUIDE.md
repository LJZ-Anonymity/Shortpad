# 控件配色

浅色和深色主题共用资源键，控件通过动态资源读取颜色。场景动作与用户自定义外观继续使用各自的配色。

- 按钮使用 `ButtonBrush`、`ButtonBorderBrush`，悬停与按下分别使用 `ButtonHoverBrush`、`ControlPressedBrush`。
- 输入框、下拉框和复选框使用各自的边界与悬停资源。键盘焦点使用 `ControlFocusBrush`。
- 辅助说明使用 `TextSecondaryBrush`。滑块轨道使用 `SliderTrackBrush`。

设计参考 [Microsoft Windows 配色指南](https://learn.microsoft.com/windows/apps/design/style/color) 和 [W3C 非文本对比度说明](https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast)。关键控件边界以 3:1、普通文字以 4.5:1 为检查目标。资源测试覆盖指定颜色对，实际界面仍需检查相邻背景、状态和缩放。
