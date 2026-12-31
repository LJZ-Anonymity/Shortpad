using Shortpad.Windows.FloatingWindows.ViewModels;
using Shortpad.Helpers.Platform;
using Shortpad.Contracts.Models;
using System.Windows.Controls;
using System.Threading.Tasks;
using Shortpad.Windows.Menus;
using Shortpad.Database.Core;
using System.Windows.Input;
using Shortpad.Managers;
using System.Windows;

namespace Shortpad.Windows.FloatingWindows
{
    public partial class FloatingActionPageWindow : Window
    {
        private readonly Shortpad.Services.Actions.TextPasteFocusTracker _pasteFocus;
        public int ActionPageIndex { get; private set; } // 当前按钮所在的页面索引
        public string TableName { get; private set; } // 表名

        private readonly FloatingActionPageWindowViewModel viewModel;
        private readonly ButtonManager buttonManager = new();
        private readonly ActionPageDatabase db3 = new();

        public FloatingActionPageWindow(int actionPageIndex, string tableName)
        {
            _pasteFocus = new(this);
            _pasteFocus.Capture();
            InitializeComponent();
            ActionPageIndex = actionPageIndex;
            TableName = tableName;

            // 创建并设置ViewModel
            viewModel = new FloatingActionPageWindowViewModel(actionPageIndex, tableName);
            this.DataContext = viewModel;
        }

        private void FloatingActionPageWindow_Loaded(object sender, RoutedEventArgs e)
        {
            WindowHelper.SetWindowPositionNearMouse(this); // 设置窗口位置
            WindowHelper.SetWindowTopmost(this); // 设置窗口置顶

            // 设置标题
            var actionPageData = db3.GetActionPageData(TableName, 0); // 从数据库中获取通用动作页面数据
            TitleTextBlock.Text = actionPageData.ActionPageName; // 设置通用标签内容
            TitleTextBlock.ToolTip = actionPageData.ActionPageName; // 设置通用标签提示

            LoadButtonData(); // 加载按钮数据
        }

        /// <summary>
        /// 加载按钮数据并绑定到按钮
        /// </summary>
        public void LoadButtonData()
        {
            viewModel.LoadButtonData(); // 让ViewModel刷新数据集合
            var buttons = ActionButtonGrid.Children.OfType<Button>().ToArray(); // 通过遍历ActionButtonGrid获取所有按钮
            // 为每个按钮加载数据
            int buttonIndex = 0;
            foreach (var button in buttons)
            {
                int row = buttonIndex / 4;
                int col = buttonIndex % 4;

                // 获取按钮数据
                var buttonData = viewModel.GetButtonData(row, col);
                if (buttonData != null) // 有数据的情况
                {
                    button.Tag = buttonData;
                    buttonManager.RefreshButtonDisplay(button, buttonData, viewModel.ButtonSize);
                }
                else // 没有数据的情况
                {
                    button.Tag = null;
                    button.Content = null;
                }
                buttonIndex++;
            }
        }

        /// <summary>
        /// 执行按钮动作
        /// </summary>
        private async void ActionButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.Tag is ButtonData buttonData)
            {
                // 执行按钮动作
                var actionManager = new ActionManager();
                await actionManager.DoActionFromUiAsync(buttonData, TableName, pasteTarget: _pasteFocus.Target);
            }
        }

        /// <summary>
        /// 标题栏鼠标左键按下拖动窗口
        /// </summary>
        private void TitleGrid_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) => DragMove(); // 允许拖动窗口

        /// <summary>
        /// 固定到桌面
        /// </summary>
        private void PinToDesktop(object sender, RoutedEventArgs e) => viewModel.IsPinned = !viewModel.IsPinned; // 切换固定状态

        /// <summary>
        /// 关闭窗口
        /// </summary>
        private void CloseWindow(object sender, RoutedEventArgs e) => Close(); // 关闭窗口

        /// <summary>
        /// 右键菜单
        /// </summary>
        private void TitleGrid_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            OperationMenu menu = new OperationMenu(0, TableName, this);
            menu.Show();
        }

        /// <summary>
        /// 按钮右键菜单
        /// </summary>
        private void ActionButton_MouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            Button button = (Button)sender;
            OperationMenu menu = new OperationMenu(button.Tag is ButtonData buttonData ? buttonData.ButtonID : 0, TableName, this);
            menu.Show();
        }

        // 关闭窗口时释放资源
        private void FloatingActionPageWindow_Unloaded(object sender, RoutedEventArgs e)
        {
            // 清理所有按钮的Tag
            var buttons = ActionButtonGrid.Children.OfType<Button>().ToArray();
            foreach (var button in buttons)
            {
                button.Tag = null;
                button.Content = null;
            }

            viewModel?.Dispose(); // 清理ViewModel
            this.DataContext = null; // 清理数据上下文
        }

        private void Border_MouseEnter(object sender, MouseEventArgs e)
        {
            ViewBorder.Visibility = Visibility.Visible;
            Border.Visibility = Visibility.Collapsed;
        }

        private void ViewBorder_MouseLeave(object sender, MouseEventArgs e)
        {
            // 只有在未固定状态下才隐藏
            if (!viewModel.IsPinned)
            {
                ViewBorder.Visibility = Visibility.Collapsed;
                Border.Visibility = Visibility.Visible;
            }
        }
    }
}
