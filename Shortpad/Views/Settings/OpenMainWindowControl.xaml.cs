using MouseButton = System.Windows.Input.MouseButton;
using Shortpad.Windows.MainWindows;
using Shortpad.Helpers.Common;
using Shortpad.Helpers.UI;
using System.Windows.Controls;
using System.Windows.Input;
using Shortpad.Managers;
using Shortpad.Services.Radial;
using System.Windows;

namespace Shortpad.Views.Settings
{
    public partial class OpenMainWindowControl : UserControl
    {
        private List<string> ShortcutKeys = new(); // 保存快捷键
        private readonly SettingManager settingManager;
        private readonly SettingWindow settingWindow;
        private bool _loadingSettings;

        public OpenMainWindowControl(Shortpad.Windows.MainWindows.SettingWindow settingWindow)
        {
            InitializeComponent();
            this.settingWindow = settingWindow;
            settingManager = settingWindow._settingManager; // 创建设置管理器
            WindowStartupLocationComboBox.ItemsSource = new[] { "系统默认", "跟随鼠标", "屏幕中心", "当前窗口中心", "上次弹出位置" };
            InitializeAsync(); // 异步初始化
        }

        // 异步初始化方法
        private async void InitializeAsync()
        {
            try { await LoadSettingsAsync(); }
            catch (Exception ex) { AppLog.Error("加载弹出面板设置失败", ex); }
        }

        // 异步加载设置
        private async Task LoadSettingsAsync()
        {
            _loadingSettings = true;
            try
            {
                await settingManager.LoadOpenMainWindowConditionsAsync();
                OpenMainWindowByMiddleMouseClickCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByMiddleMouseClick; // 按下中键
                OpenMainWindowByX1MouseClickCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByX1MouseClick; // 按下X1键
                OpenMainWindowByX2MouseClickCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByX2MouseClick; // 按下X2键
                OpenMainWindowByCtrl_MiddleMouseClickCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByCtrl_MiddleMouseClick; // Ctrl+中键单击
                OpenMainWindowByCtrl_RightMouseClickCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByCtrl_RightMouseClick; // Ctrl+右键单击
                OpenMainWindowByMiddleMouseClickLongerCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByMiddleMouseClickLonger; // 长按中键
                OpenMainWindowByRightMouseClickLongerCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByRightMouseClickLonger; // 长按右键
                OpenMainWindowByRightMouseClick_MoveCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByRightMouseClick_Move; // 按右键移动
                OpenMainWindowByCtrlCheckBox.IsChecked = settingManager.openMainWindowConditions.OpenMainWindowByCtrl; // 单击Ctrl键
                WindowStartupLocationComboBox.SelectedIndex = settingManager.openMainWindowConditions.WindowStartupLocation; // 功能面板打开位置
            }
            finally { _loadingSettings = false; RefreshTriggerAvailability(); }
        }

        // 勾选框点击事件
        private void CheckBox_Click(object sender, RoutedEventArgs e)
        {
            var checkBox = sender as CheckBox;
            if (checkBox == null) return;
            bool value = checkBox.IsChecked == true;
            switch (checkBox.Name)
            {
                case "OpenMainWindowByMiddleMouseClickCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByMiddleMouseClick = value;
                    break;
                case "OpenMainWindowByX1MouseClickCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByX1MouseClick = value;
                    break;
                case "OpenMainWindowByX2MouseClickCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByX2MouseClick = value;
                    break;
                case "OpenMainWindowByCtrl_MiddleMouseClickCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByCtrl_MiddleMouseClick = value;
                    break;
                case "OpenMainWindowByCtrl_RightMouseClickCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByCtrl_RightMouseClick = value;
                    break;
                case "OpenMainWindowByMiddleMouseClickLongerCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByMiddleMouseClickLonger = value;
                    break;
                case "OpenMainWindowByRightMouseClickLongerCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByRightMouseClickLonger = value;
                    break;
                case "OpenMainWindowByRightMouseClick_MoveCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByRightMouseClick_Move = value;
                    break;
                case "OpenMainWindowByCtrlCheckBox":
                    settingManager.openMainWindowConditions.OpenMainWindowByCtrl = value;
                    break;
                default:
                    return;
            }
            RefreshTriggerAvailability();
            settingWindow.RefreshRadialTriggerChoices();
        }

        private void RefreshTriggerAvailability()
        {
            int reserved = settingWindow.ReservedRadialTrigger;
            foreach (var (box, key) in new[]
            {
                (OpenMainWindowByMiddleMouseClickLongerCheckBox, RadialTriggers.Middle),
                (OpenMainWindowByRightMouseClickLongerCheckBox, RadialTriggers.Right),
                (OpenMainWindowByRightMouseClick_MoveCheckBox, RadialTriggers.Right)
            })
            {
                bool conflict = key == reserved;
                box.IsEnabled = !conflict || box.IsChecked == true;
                if (conflict)
                {
                    box.ToolTip = "已被轮盘触发占用；请先修改轮盘设置。";
                    ToolTipService.SetShowOnDisabled(box, true);
                }
            }
        }

        // 下拉框选择改变事件
        private void ComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var comboBox = sender as ComboBox;
            if (comboBox == null || _loadingSettings || comboBox.SelectedIndex < 0 || settingManager.openMainWindowConditions == null) return;
            switch (comboBox.Name)
            {
                case "WindowStartupLocationComboBox":
                    settingManager.openMainWindowConditions.WindowStartupLocation = comboBox.SelectedIndex;
                    break;
                default:
                    return;
            }
        }

        // 基础设置-弹出面板-弹出面板
        private void OpenMainWindowButton_Click(object sender, RoutedEventArgs e)
        {
            settingManager.SetGridVisible(OpenMainWindowButtonGrid, MainGrid); // 设置Grid可见性
        }

        // 测试鼠标按键名称
        private void TestMouseKey(object sender, MouseButtonEventArgs e)
        {
            switch (e.ChangedButton)
            {
                case MouseButton.Left:
                    TestButton.Content = "左键";
                    break; // 左键
                case MouseButton.Right:
                    TestButton.Content = "右键";
                    break; // 右键
                case MouseButton.Middle:
                    TestButton.Content = "中键";
                    break; // 中键
                case MouseButton.XButton1:
                    TestButton.Content = "X1键";
                    break; // X1键
                case MouseButton.XButton2:
                    TestButton.Content = "X2键";
                    break; // X2键
                default:
                    TestButton.Content = "未知按键";
                    break; // 未知按键
            }
        }

        // 鼠标悬停在测试按钮上时，全局钩子不应触发呼出/隐藏逻辑
        private void TestButton_MouseEnter(object sender, MouseEventArgs e) =>
            TestButtonHoverState.IsHovered = true;

        private void TestButton_MouseLeave(object sender, MouseEventArgs e) =>
            TestButtonHoverState.IsHovered = false;

        // 阻止文本输入
        private void DIY_ShortcutKeys_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = true; // 阻止文本输入
        }

        // 自定义快捷键
        private void DIY_ShortcutKeys_KeyDown(object sender, KeyEventArgs e)
        {
            //if (DIY_ShortcutKeys.IsFocused)
            //{
            //    InputMethod.SetIsInputMethodEnabled(DIY_ShortcutKeys, false); // 禁用输入法
            //    string shortcut = ShortcutHelper.GetShortcutString(e);
            //    DIY_ShortcutKeys.Text = shortcut;
            //}
        }

        // 当快捷键输入框获得焦点时，切换输入法为英文
        private void DIY_ShortcutKeys_GotFocus(object sender, RoutedEventArgs e)
        {
            //InputMethod.SetPreferredImeState(DIY_ShortcutKeys, InputMethodState.Off); // 关闭输入法，强制英文
        }

        // 清除之前的输入
        private void DIY_ShortcutKeys_PreviewKeyUp(object sender, KeyEventArgs e)
        {
            ShortcutKeys.Clear();
        }

        // 清除文本框内容
        private void ClearDIY_ShortcutKeys(object sender, RoutedEventArgs e)
        {
            //DIY_ShortcutKeys.Text = null;
            ShortcutKeys.Clear();
        }

        // 清理资源
        private void OpenMainWindowGrid_Unloaded(object sender, RoutedEventArgs e)
        {
            TestButtonHoverState.IsHovered = false;
            ShortcutKeys.Clear();
        }
    }
}
