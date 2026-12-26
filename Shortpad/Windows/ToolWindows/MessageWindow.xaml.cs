using System.Windows.Input;
using Shortpad.Helpers.UI;
using System.Windows;
using System;

namespace Shortpad.Windows.ToolWindows
{
    public partial class MessageWindow : Window
    {
        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="tytle"> 标题 </param>
        /// <param name="message"> 消息内容 </param>
        public MessageWindow(string tytle, string message, bool startupSafe = false)
        {
            InitializeComponent();
            if (startupSafe)
            {
                // 启动早期使用独立主题字典，避免初始化依赖数据库的 AppStateManager。
                string theme = ThemePreference.IsStartupDarkMode() ? "DarkTheme" : "LightTheme";
                Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri($"/Shortpad.UI;component/Themes/{theme}.xaml", UriKind.Relative)
                });
            }
            else AppThemeHelper.AttachWindow(this);
            TitileTextBlock.Text = tytle; // 设置标题
            MessageTextBlock.Text = message; // 设置消息
        }

        // 点击按钮关闭窗口
        private void Button_Click(object sender, RoutedEventArgs e) => Close();

        // 允许拖动窗口
        private void Grid_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        protected override void OnClosed(EventArgs e)
        {
            TitileTextBlock.Text = null; // 清空标题
            MessageTextBlock.Text = null; // 清空消息
            base.OnClosed(e);
        }
    }
}