using Shortpad.Views.Actions.Editors;
using System.Collections.ObjectModel;
using Shortpad.Windows.ToolWindows;
using Shortpad.Windows.AddWindows;
using Shortpad.Managers.Platform;
using Shortpad.Contracts.Models;
using System.Windows.Controls;
using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Data;
using Shortpad.Helpers.UI;
using Shortpad.Managers;
using Shortpad.Database;
using Shortpad.Models;
using System.Windows;
using System.IO;

namespace Shortpad.Windows.MainWindows
{
    public partial class FindAppsWindow : Window
    {
        public delegate void ApplicationSelectedEventHandler(object sender, ApplicationSelectedEventArgs e); // 选中应用事件
        private static WeakReference<FindAppsWindow> _findAppsWindowRef = new(null); // 避免内存泄漏
        public event ApplicationSelectedEventHandler ApplicationSelected; // 选中应用事件
        private ObservableCollection<AppInfo> _allApplications = new(); // 所有应用
        private WindowSelectWindow windowSelectWindow;
        private ICollectionView _applicationView; // ICollectionView接口
        private ScrollViewer scrollViewer; // 滚动条
        private int _loadVersion;
        public string SearchHighlight
        {
            get => (string)GetValue(SearchHighlightProperty);
            set => SetValue(SearchHighlightProperty, value);
        }
        public static readonly DependencyProperty SearchHighlightProperty = DependencyProperty.Register(
            nameof(SearchHighlight), typeof(string), typeof(FindAppsWindow), new PropertyMetadata(""));
        private readonly System.Windows.Threading.DispatcherTimer _searchDelay = new()
        {
            Interval = TimeSpan.FromMilliseconds(60)
        };

        private static T FindAncestor<T>(DependencyObject dependencyObject) where T : DependencyObject
        {
            var parent = VisualTreeHelper.GetParent(dependencyObject);
            if (parent == null) return null;
            if (parent is T t) return t;
            return FindAncestor<T>(parent);
        } // 辅助方法：查找祖先元素
        public static FindAppsWindow findAppsWindow
        {
            get
            {
                if (_findAppsWindowRef.TryGetTarget(out var window))
                    return window; // 如果弱引用有效，返回窗口
                return null; // 弱引用无效，返回null
            }
            set
            {
                _findAppsWindowRef = new WeakReference<FindAppsWindow>(value); // 设置弱引用
            }
        } // 避免内存泄漏
        public class ApplicationSelectedEventArgs : EventArgs
        {
            public AppInfo SelectedApp { get; set; }
        } // 传递选中的应用
        public AppInfo SelectedApp { get; set; } // 选中的应用

        public FindAppsWindow()
        {
            InitializeComponent(); // 初始化窗口的UI组件
            AppThemeHelper.AttachWindow(this);
            SearchTextBox.Focus(); // 让搜索框获得焦点
            _applicationView = CollectionViewSource.GetDefaultView(_allApplications); // 创建视图
            ApplicationsListView.ItemsSource = _applicationView; // 绑定 ItemsSource
            _searchDelay.Tick += (_, _) => { _searchDelay.Stop(); SearchApps(); };
        }

        // UI加载完成后加载应用
        private void LoadApplications(object sender, EventArgs e) => LoadApplications();

        /// <summary>
        /// 构造按名称匹配的过滤器；关键字为空时返回 null，表示不过滤。
        /// </summary>
        private static Predicate<object>? BuildFilter(string searchText) =>
            string.IsNullOrEmpty(searchText)
                ? null
                : item => item is AppInfo app
                          && app.Name.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0;

        // 加载应用
        private async void LoadApplications()
        {
            int version = ++_loadVersion;

            try
            {
                // 使用AppManager加载应用
                AppManager appManager = new();
                var apps = await Task.Run(() => appManager.LoadAllApplicationsAsync());
                if (version != _loadVersion) return;
                string searchText = SearchTextBox.Text.Trim();

                // 整体替换而不是逐个 Add，避免每项都触发一次集合变更通知
                _allApplications = new ObservableCollection<AppInfo>(apps);
                SearchHighlight = searchText;

                _applicationView = CollectionViewSource.GetDefaultView(_allApplications);
                _applicationView.Filter = BuildFilter(searchText);
                ApplicationsListView.ItemsSource = _applicationView;
            }
            catch { }
            finally
            {
                if (version == _loadVersion) InitializeScrollBar();
            }
        }

        // 初始化滚动条
        private void InitializeScrollBar()
        {
            scrollViewer = GetScrollViewer(ApplicationsListView); // 获取ListView的ScrollViewer
            if (scrollViewer == null) return;

            // 初始化纵向滚动条
            VerticalScrollBar.Maximum = scrollViewer.ScrollableHeight; // 设置最大值
            VerticalScrollBar.ViewportSize = scrollViewer.ViewportHeight; // 设置视口大小
            VerticalScrollBar.Value = scrollViewer.VerticalOffset; // 设置当前值

            // 初始化横向滚动条
            HorizontalScrollBar.Maximum = scrollViewer.ScrollableWidth; // 设置最大值
            HorizontalScrollBar.ViewportSize = scrollViewer.ViewportWidth; // 设置视口大小
            HorizontalScrollBar.Value = scrollViewer.HorizontalOffset; // 设置当前值
        }

        /// <summary>
        /// 获取Visual的ScrollViewer
        /// </summary>
        /// <param name="visual"> 要查找的Visual </param>
        private ScrollViewer GetScrollViewer(Visual visual)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(visual); i++)
            {
                Visual child = VisualTreeHelper.GetChild(visual, i) as Visual; // 获取子元素
                if (child != null) // 如果子元素不为空
                {
                    ScrollViewer scrollViewer = child as ScrollViewer; // 尝试转换为ScrollViewer
                    if (scrollViewer != null) // 如果是ScrollViewer
                        return scrollViewer; // 返回ScrollViewer
                    scrollViewer = GetScrollViewer(child); // 递归查找
                    if (scrollViewer != null) // 如果找到ScrollViewer
                        return scrollViewer; // 返回ScrollViewer
                }
            }
            return null; // 未找到返回空
        }

        // 文本框内容改变时，进行查找
        private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _searchDelay.Stop();
            _searchDelay.Start();
        }
        // 通过应用名称在ListView中查找应用
        private void SearchButton_Click(object sender, RoutedEventArgs e)
           => SearchApps();

        /// <summary>
        /// 根据搜索框输入内容，过滤应用列表，并同步高亮关键字。
        /// </summary>
        private void SearchApps()
        {
            string searchText = SearchTextBox.Text.Trim(); // 获取搜索框输入的文本，并去除首尾空格

            // 只通知已生成的可见行更新高亮。
            SearchHighlight = searchText;

            _applicationView.Filter = BuildFilter(searchText);
        }

        // 刷新ListView
        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            AppManager appManager = new();
            appManager.ClearCache(); // 清空缓存
            Shortpad.Services.Search.WindowsSearchService.InvalidateApplications();

            LoadApplications(); // 重新加载应用
        }

        // 在文件管理器中定位应用
        private void BrowseButton_Click(object sender, RoutedEventArgs e)
        {
            AddActionWindow addWindow = Application.Current.Windows.OfType<AddActionWindow>().FirstOrDefault(); // 获取AddWindow实例
            OpenFileEditor openFile = addWindow.ActionInfoGrid.Children[0] as OpenFileEditor;
            openFile.ChooseProcess(null, null); // 调用选择进程的方法
        }
        
        // 选择窗口按钮点击事件
        private void SelectWindowButton_Click(object sender, RoutedEventArgs e)
        {
            windowSelectWindow = new();
            windowSelectWindow.WindowSelected += OnWindowSelected; // 订阅 WindowSelected 事件
            windowSelectWindow.StartSelecting(this); // 开始选择窗口
        }

        // 处理选中的窗口
        private void OnWindowSelected(object sender, WindowSelectWindow.WindowSelectedEventArgs e)
        {
            if (!string.IsNullOrEmpty(e.ProcessPath) || e.WindowHandle != IntPtr.Zero)
            {
                try
                {
                    AppInfo selectedApp;
                    if (e.ProcessPath.StartsWith("hwnd:", StringComparison.OrdinalIgnoreCase))
                    {
                        string windowName = !string.IsNullOrEmpty(e.WindowTitle)
                            ? e.WindowTitle
                            : "系统窗口";

                        selectedApp = new AppInfo
                        {
                            Name = windowName,
                            Location = e.ProcessPath,
                            Tag = e.ProcessPath
                        };
                    }
                    else // 普通应用程序窗口：使用进程路径
                    {
                        selectedApp = new AppInfo
                        {
                            Name = Path.GetFileNameWithoutExtension(e.ProcessPath),
                            Location = e.ProcessPath,
                            Tag = e.ProcessPath
                        };
                    }

                    if (e.ProcessIcon != null)
                        selectedApp.Icon = e.ProcessIcon;

                    SelectedApp = selectedApp;
                    ApplicationSelected?.Invoke(this, new ApplicationSelectedEventArgs { SelectedApp = selectedApp });
                    this.Close();
                }
                catch { }
                finally
                {
                    windowSelectWindow?.Close();
                }
            }
        }

        // 选中软件后启用保存Button
        private void ApplicationsListView_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            var selectedItem = ApplicationsListView.SelectedItem as AppInfo;
            SelectedApp = selectedItem; // 选中的应用
            if (SaveButton != null) SaveButton.IsEnabled = selectedItem != null;
        }

        // 双击选中应用直接保存
        private void SaveApplication(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (ApplicationsListView.SelectedItem is AppInfo)
            {
                SaveApp(sender, e); // 保存程序
            }
        }

        // 保存程序
        private void SaveApp(object sender, RoutedEventArgs e)
        {
            if (ApplicationsListView.SelectedItem is not AppInfo selected) return;
            SelectedApp = selected;
            ApplicationSelected?.Invoke(this, new ApplicationSelectedEventArgs { SelectedApp = SelectedApp }); // 触发事件，通知其他窗口应用被选中
            this.Close(); // 关闭窗口
        }

        // 关闭FindAppsWindow
        private void CloseThisWindow(object sender, RoutedEventArgs e) => Close();

        // 复制应用地址
        private void CopyLocation(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            var listViewItem = FindAncestor<ListViewItem>((DependencyObject)e.OriginalSource); // 获取右键点击的 ListViewItem
            if (listViewItem != null)
            {
                AppInfo selectedApp = listViewItem.DataContext as AppInfo; // 获取选中的应用
                if (selectedApp != null && !string.IsNullOrEmpty(selectedApp.Location))
                {                    
                    string directoryPath = Path.GetDirectoryName(selectedApp.Location); // 提取文件所在目录路径
                    if (!string.IsNullOrEmpty(directoryPath))
                    {                        
                        Clipboard.SetText(directoryPath); // 复制目录路径到剪贴板
                        var toast = new ToastManager(); // 消息提醒管理器
                        toast.Show("文件夹路径已复制到剪贴板！", ToastType.Common); // 弹出消息提醒
                    }
                }
            }
        }

        // 同步滚动条数据
        private void VerticalScrollBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => scrollViewer?.ScrollToVerticalOffset(e.NewValue);
        private void HorizontalScrollBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => scrollViewer?.ScrollToHorizontalOffset(e.NewValue);
        private void ListViewScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (scrollViewer == null) return;
            // 更新纵向滚动条
            VerticalScrollBar.Maximum = scrollViewer.ScrollableHeight; // 设置最大值
            VerticalScrollBar.ViewportSize = scrollViewer.ViewportHeight; // 设置视口大小
            VerticalScrollBar.Value = scrollViewer.VerticalOffset; // 设置当前值

            // 更新横向滚动条
            HorizontalScrollBar.Maximum = scrollViewer.ScrollableWidth; // 设置最大值
            HorizontalScrollBar.ViewportSize = scrollViewer.ViewportWidth; // 设置视口大小
            HorizontalScrollBar.Value = scrollViewer.HorizontalOffset; // 设置当前值
        }

        // 关闭窗口前，释放资源
        protected override void OnClosed(EventArgs e)
        {
            ++_loadVersion;
            _searchDelay.Stop();
            // 取消事件订阅
            if (windowSelectWindow != null)
            {
                windowSelectWindow.WindowSelected -= OnWindowSelected;
                windowSelectWindow.Close();
                windowSelectWindow = null;
            }
            
            ApplicationSelected = null; // 清理事件
            _applicationView = null; // 清理视图

            // 清理应用列表
            _allApplications?.Clear(); // 清空应用列表
            _allApplications = null; // 清理应用列表

            // 清理静态引用
            findAppsWindow = null; // 清理静态引用

            // 调用基类的 OnClosed 方法
            base.OnClosed(e); // 调用基类的 OnClosed 方法
        }
    }
}
