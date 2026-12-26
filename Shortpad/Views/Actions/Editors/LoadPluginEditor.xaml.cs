using Shortpad.Contracts.Plugins;
using System.Windows.Media.Imaging;
using Shortpad.Windows.AddWindows;
using Shortpad.Contracts.Models;
using System.Windows.Controls;
using Shortpad.Database.Core;
using Shortpad.Plugins;
using Shortpad.Managers;
using Microsoft.Win32;
using Shortpad.Models;
using WpfAnimatedGif;
using System.Windows;
using System.IO;

namespace Shortpad.Views.Actions.Editors
{
    /// <summary>
    /// 扩展加载控件
    /// </summary>
    public partial class LoadPluginEditor : UserControl, IActionEditor
    {
        #region 字段和属性
        
        private Shortpad.Windows.AddWindows.AddActionWindow _addWindow; // AddWindow 的引用
        private readonly IconManager _iconManager = new(); // 图标管理器接口
        private ButtonDatabase _buttonDb = new(); // 按钮数据库
        private string _selectedPath; // 选中的文件夹路径
        private bool isLoading = true; // 是否正在加载

        #region IActionEditor
        public ActionType GetActionType() => ActionType.LoadPlugin;
        public string GetLocation() => LocationTextBox.Text;
        public string GetData1() => "";
        public string GetData2() => "";
        public string GetData3() => "";

        #endregion

        #endregion

        #region 构造函数和初始化

        /// <summary>
        /// 构造函数
        /// </summary>
        public LoadPluginEditor(Shortpad.Windows.AddWindows.AddActionWindow addWindow)
        {
            _addWindow = addWindow; // 保存 AddWindow 的引用
            InitializeComponent();
        }

        // 控件加载事件
        private void LoadPlugin_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            ExecuteChoiceAction(); // 根据上个窗口数据执行对应命令
            isLoading = false; // 加载完成
        }

        #endregion

        #region 数据加载和处理

        // 根据上个窗口数据执行对应命令
        private void ExecuteChoiceAction()
        {
            if (_addWindow.Choice == 0) // 编辑动作
            {
                LoadButtonInformation(); // 加载动作信息
            }
        }

        // 加载按钮信息
        private void LoadButtonInformation()
        {
            ButtonData buttonData = _buttonDb.GetButtonDataByID(_addWindow.ButtonID, _addWindow.TableName); // 获取按钮数据
            if (buttonData.ActionType != ActionType.LoadPlugin) return; // 验证动作类型
            UpdateUIFromButtonData(buttonData); // 更新UI
        }

        /// <summary>
        /// 从按钮数据更新UI
        /// </summary>
        private void UpdateUIFromButtonData(ButtonData buttonData)
        {
            UpdateTitleFromButtonData(buttonData); // 更新标题
            LocationTextBox.Text = buttonData.Location; // 设置路径
            _selectedPath = buttonData.Location; // 保存路径
            UpdateIconFromButtonData(buttonData); // 更新图标
            _addWindow.DescriptionTextBox.Text = buttonData.Description; // 设置描述
            _addWindow.UpdateTooltip(); // 更新提示
            LoadPluginInfo(_selectedPath, false); // 加载插件信息，但不覆盖图标
        }

        /// <summary>
        /// 更新标题
        /// </summary>
        private void UpdateTitleFromButtonData(ButtonData buttonData)
        {
            if (!string.IsNullOrWhiteSpace(buttonData.Title))
            {
                _addWindow.ButtonTitle.Visibility = Visibility.Visible; // 设置标题可见
                _addWindow.ButtonTitle.Text = buttonData.Title; // 设置标题文本
            }
            _addWindow.TitleTextBox.Text = buttonData.Title; // 设置标题文本
        }

        /// <summary>
        /// 更新图标
        /// </summary>
        private void UpdateIconFromButtonData(ButtonData buttonData)
        {
            if (string.IsNullOrEmpty(buttonData.ImagePath)) return; // 如果图标路径为空，则返回
            _addWindow.SetButtonImage(buttonData.ImagePath); // 设置图标
            _addWindow.iconPath = buttonData.ImagePath; // 同步iconPath
        }

        #endregion

        #region 扩展选择和加载

        // 打开菜单
        private void OpenContextMenu(object sender, RoutedEventArgs e)
        {
            LoadPluginPopup.IsOpen = true; // 打开弹出菜单
        }

        // 复制地址
        private void CopyLocation(object sender, RoutedEventArgs e)
        {
            string clipboardText = System.Windows.Clipboard.GetText(); // 获取剪贴板文本
            LocationTextBox.Text = ButtonManager.ProcessLocation(clipboardText); // 设置地址栏文本
            try
            {
                LoadPluginInfo(LocationTextBox.Text); // 加载插件信息
            }
            catch
            {
                var toast = new ToastManager(); // 创建ToastManager
                toast.Show("插件信息加载失败", ToastType.Error); // 显示错误提示
            }
            LoadPluginPopup.IsOpen = false; // 关闭弹出菜单
        }

        // 选择插件按钮点击事件
        private void SelectExtensionButton_Click(object sender, RoutedEventArgs e)
        {
            var selectedPath = ShowFileDialog(); // 改为选择文件
            if (string.IsNullOrEmpty(selectedPath)) return;

            _selectedPath = selectedPath; // 设置选中的路径
            LoadPluginInfo(selectedPath); // 加载插件信息
            _addWindow.SaveButton.IsEnabled = true; // 如果文件夹里有.dll文件，则启用保存按钮
        }

        /// <summary>
        /// 显示文件选择对话框
        /// </summary>
        private string ShowFileDialog()
        {
            string extensionsDir = Path.Combine(AppContext.BaseDirectory, "Extensions");
            Directory.CreateDirectory(extensionsDir);

            var dialog = new OpenFileDialog()
            {
                Filter = "插件模块 (*.dll)|*.dll",
                InitialDirectory = extensionsDir, // 默认路径（安装目录下的 Extensions）
                Title = "选择插件模块DLL文件"
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null; // 如果选择文件，则返回文件路径，否则返回null
        }

        /// <summary>
        /// 加载插件信息
        /// </summary>
        private void LoadPluginInfo(string dllPath, bool setIcon = true)
        {
            var toast = new ToastManager();
            if (!File.Exists(dllPath) || !dllPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                toast.Show("未找到插件DLL文件", ToastType.Error); // 如果未找到插件DLL文件，则显示错误提示
                return;
            }

            try
            {
                var assembly = System.Reflection.Assembly.LoadFrom(dllPath);
                var moduleType = assembly.GetTypes()
                    .FirstOrDefault(t => typeof(IPluginModule).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);

                if (moduleType == null)
                {
                    toast.Show("未找到有效的插件模块类型", ToastType.Error); // 如果未找到有效的插件模块类型，则显示错误提示
                    return;
                }

                var module = (IPluginModule)Activator.CreateInstance(moduleType); // 创建插件模块实例

                // 用模块属性更新UI
                NameTextBlock.Text = module.Name;
                VersionTextBlock.Text = module.Version?.ToString() ?? string.Empty;
                AuthorTextBlock.Text = module.Author;
                DescriptionTextBlock.Text = module.Description;
                LocationTextBox.Text = dllPath;
                _addWindow.TitleTextBox.Text = module.Name;
                _addWindow.DescriptionTextBox.Text = module.Description;
                _addWindow.UpdateTooltip();

                // 根据参数决定是否设置插件模块图标
                if (setIcon)
                {
                    SetPluginModuleImage(module);
                }
            }
            catch
            {
                toast.Show("插件信息加载失败！", ToastType.Error); // 如果加载插件信息失败，则显示错误提示
                NameTextBlock.Text = "未知";
                VersionTextBlock.Text = "未知";
                AuthorTextBlock.Text = "未知";
                DescriptionTextBlock.Text = "未知";
                LocationTextBox.Text = dllPath;
                _addWindow.TitleTextBox.Text = Path.GetFileNameWithoutExtension(dllPath);
                _addWindow.DescriptionTextBox.Text = "运行插件" + Path.GetFileNameWithoutExtension(dllPath);
                _addWindow.UpdateTooltip();
            }
        }

        // 调整地址栏高度
        private void LocationTextBox_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (isLoading) return; // 防止在加载过程中调整大小
            if (_addWindow != null)
            {
                double heightChange = e.NewSize.Height - e.PreviousSize.Height; // 计算文本框高度变化量
                _addWindow.Height += heightChange; // 调整窗口高度
                Thickness currentMargin = Grid1.Margin; // 获取当前的Margin
                Thickness newMargin = new Thickness(0, currentMargin.Top + heightChange, 0, 0); // 创建一个新的Margin对象，只修改Top属性
                Grid1.Margin = newMargin; // 将新的Margin赋给Grid1
            }
        }

        // 地址栏文本变化事件
        private void LocationTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            _addWindow.UpdateSaveAvailability(ActionType.LoadPlugin, LocationTextBox.Text);
            if(string.IsNullOrWhiteSpace(LocationTextBox.Text))
            {
                Grid1.Visibility = Visibility.Collapsed; // 隐藏Grid1
            }
            else
            {
                Grid1.Visibility = Visibility.Visible; // 显示Grid1
            }
        }

        /// <summary>
        /// 设置插件模块图标
        /// </summary>
        private void SetPluginModuleImage(IPluginModule module)
        {
            try
            {
                if (module.IconData != null && module.IconData.Length > 0)
                {
                    // 将字节数组转换为BitmapImage
                    using var stream = new MemoryStream(module.IconData);
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.StreamSource = stream;
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.EndInit();
                    bitmap.Freeze();

                    // 保存图标到临时文件并设置按钮图标
                    string tempIconPath = SaveIconToTempFile(bitmap);
                    if (!string.IsNullOrEmpty(tempIconPath))
                    {
                        _addWindow.SetButtonImage(tempIconPath);
                    }
                    else
                    {
                        _addWindow.ButtonImage.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    // 如果没有图标数据，使用默认图标或隐藏图标
                    _addWindow.ButtonImage.Visibility = Visibility.Collapsed;
                }
            }
            catch (Exception ex)
            {
                // 图标加载失败时，使用默认处理
                _addWindow.ButtonImage.Visibility = Visibility.Collapsed;
                var toast = new ToastManager();
                toast.Show($"图标加载失败: {ex.Message}", ToastType.Warning);
            }
        }

        /// <summary>
        /// 将BitmapImage保存为临时文件
        /// </summary>
        private string SaveIconToTempFile(BitmapImage bitmap)
        {
            try
            {
                // 创建临时文件路径
                string tempPath = Path.Combine(Path.GetTempPath(), $"extension_icon_{Guid.NewGuid()}.png");
                
                // 创建编码器
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                
                // 保存到文件
                using (var fileStream = new FileStream(tempPath, FileMode.Create))
                {
                    encoder.Save(fileStream);
                }
                
                return tempPath;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"保存临时图标文件失败: {ex.Message}");
                return null;
            }
        }

        #endregion

        #region 保存和清理

        // 卸载时释放资源
        private void LoadPlugin_Unloaded(object sender, System.Windows.RoutedEventArgs e)
        {
            _addWindow = null; // 释放AddWindow的引用
            ClearPluginInfo(); // 清除插件信息
        }

        // 清除插件信息
        private void ClearPluginInfo()
        {
            _selectedPath = null; // 清除选中的路径
            NameTextBlock.Text = ""; // 清除插件名称
            VersionTextBlock.Text = ""; // 清除插件版本
            DescriptionTextBlock.Text = ""; // 清除插件描述
            AuthorTextBlock.Text = ""; // 清除插件作者
        }
        #endregion
    }
}