using Shortpad.Views.Actions.Editors;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;
using Shortpad.Windows.MainWindows;
using Shortpad.Windows.ToolWindows;
using Shortpad.Helpers.Business;
using Shortpad.Contracts.Models;
using Shortpad.Helpers.Platform;
using Shortpad.Models.Settings;
using System.Windows.Controls;
using Shortpad.Database.Core;
using System.Windows.Input;
using System.Windows.Media;
using Shortpad.Helpers.UI;
using System.Diagnostics;
using Shortpad.Managers;
using Shortpad.UI.Media;
using Shortpad.Windows;
using Shortpad.Models;
using WpfAnimatedGif;
using System.Windows;
using System.Media;
using System.IO;

namespace Shortpad.Windows.AddWindows
{
    public partial class AddActionWindow : Window
    {
        private const string DEFAULT_IMAGE_PATH = "pack://application:,,,/Resources/Images/States/app_enabled.png";

        private readonly ActionManager actionManager = new();
        private readonly ButtonManager buttonManager = new();
        private readonly IconManager iconManager = new();
        private WindowSelectWindow windowSelectWindow;
        private FindAppsWindow findAppsWindow; // FindAppsWindow 的实例引用
        private string selectedImagePath; // 选中的图片路径
        private Appearance _appearance; // 外观设置
        internal ButtonData? InitialActionData { get; private set; }
        private readonly bool inlineMode;
        internal ButtonData? InlineResult { get; private set; }
        private bool isLoading = true; // 是否正在加载
        private bool isEditMode; // 是否为编辑模式
        public string iconPath; // 图标路径

        public int ButtonID { get; private set; } // 当前按钮
        public string TableName { get; private set; } // 表名
        public int Choice { get; private set; } // 选择添加动作类型

        /*
         * 构造函数参数说明：
         * choice：
         * 0：编辑动作
         * 1：启动软件
         * 2：打开文件
         * 3：打开文件夹
         * 4：打开网址
         * 5：加载插件
         */

        /// <summary>
        /// 构造函数
        /// </summary>
        /// <param name="currentbutton"> 当前按钮 </param>
        /// <param name="tableName"> 表名 </param>
        /// <param name="choice"> 选择添加动作类型 </param>
        public AddActionWindow(int currentbutton, string tableName, int choice, bool inline = false, ButtonData? initial = null)
        {
            inlineMode = inline;
            InitialActionData = initial;
            ButtonID = currentbutton; // 当前按钮
            TableName = tableName; // 表名
            Choice = choice; // 选择添加动作类型
            _appearance = SettingDatabase.GetAppearanceSettings().FirstOrDefault(); // 获取外观设置
            InitializeComponent(); // 初始化窗口组件
            if (inlineMode) ActionSequenceItem.Visibility = Visibility.Collapsed;
            AppThemeHelper.AttachWindow(this);
            SetButtonViewBackground(); // 设置初始背景色
            ExecuteChoiceAction(); // 执行对应命令
        }

        // 初始化标题和Button视图，并根据上个窗口数据执行对应命令
        private void AddWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (!isLoading) return;
            InitializeTitle(); // 初始化标题
            SetDefaultImage(); // 设置默认图标
            if (InitialActionData is { } data)
            {
                TitleTextBox.Text = data.Title ?? "";
                DescriptionTextBox.Text = data.Description ?? "";
                if (!string.IsNullOrWhiteSpace(data.ImagePath)) SetButtonImage(data.ImagePath);
            }
            isLoading = false; // 加载完成
        }

        // 初始化标题
        private void InitializeTitle()
        {
            string pageName = TableName; // 页面名称
            if (Choice != 0) // 如果不是编辑动作
            {
                switch (TableName)
                {
                    case "_global":
                        pageName = "默认全局动作"; // 页面名称
                        break; // 默认全局动作
                    case "taskbar":
                        pageName = "默认任务栏动作"; // 页面名称
                        break; // 默认任务栏动作
                    case "desktop":
                        pageName = "默认桌面动作"; // 页面名称
                        break; // 默认桌面动作
                    case "common":
                        pageName = "默认"; // 页面名称
                        break; // 默认动作
                }
            }
            else // 如果是编辑动作
                pageName = ""; // 页面名称
            int page = (ButtonID / 100) + 1; // 计算页码
            int row = (ButtonID / 10) % 10; // 计算行号
            int column = ButtonID % 10; // 计算列号
            Title = $"新动作--{pageName}第{page}页{row}行{column}列--编辑动作"; // 设置标题
        }

        // 根据上个窗口数据执行对应命令
        private void ExecuteChoiceAction()
        {
            switch (Choice) // 根据选择执行对应命令
            {
                case 0: // 编辑动作
                    LoadActionInfo(); // 加载动作信息
                    break; // 编辑动作, 加载动作信息
                case 1: // 启动软件
                case 2: // 打开文件
                case 3: // 打开文件夹
                    ChoiceComboBox.SelectedIndex = 0;
                    ActionInfoGrid.Children.Add(new OpenFileEditor(this)); // 添加 OpenFile 控件到布局中
                    break; // 选择文件
                case 4:
                    ChoiceComboBox.SelectedIndex = 1;
                    ActionInfoGrid.Children.Add(new OpenWebsiteEditor(this)); // 添加 OpenWebsite 控件到布局中
                    break; // 选择网址
                case 5:
                    ChoiceComboBox.SelectedIndex = 2;
                    ActionInfoGrid.Children.Add(new LoadPluginEditor(this)); // 添加 LoadPlugin 控件到布局中
                    break; // 加载插件
                case 6:
                    ChoiceComboBox.SelectedIndex = 3;
                    ActionInfoGrid.Children.Add(new CommandEditor(this));
                    break;
                case 7:
                    ChoiceComboBox.SelectedIndex = 5;
                    ActionInfoGrid.Children.Add(new TextSnippetEditor(this));
                    break;
                case 8:
                    ChoiceComboBox.SelectedIndex = 6;
                    ActionInfoGrid.Children.Add(new ActionSequenceEditor(this));
                    break;
                default:
                    break; // 其他情况
            }
        }

        // 编辑动作，加载动作信息
        private void LoadActionInfo()
        {
            var db = new ButtonDatabase();
            var buttonData = inlineMode ? InitialActionData : db.GetButtonDataByID(ButtonID, TableName);
            InitialActionData = buttonData;
            if (buttonData == null) return;
            switch (buttonData.ActionType)
            {
                case ActionType.OpenUri:
                case ActionType.OpenFile:
                case ActionType.OpenUwpApp:
                    ChoiceComboBox.SelectedIndex = 0;
                    ActionInfoGrid.Children.Add(new OpenFileEditor(this)); // 添加 OpenFile 控件到布局中
                    break;
                case ActionType.OpenWebsite:
                    ChoiceComboBox.SelectedIndex = 1;
                    ActionInfoGrid.Children.Add(new OpenWebsiteEditor(this)); // 添加 OpenWebsite 控件到布局中
                    break;
                case ActionType.LoadPlugin:
                    ChoiceComboBox.SelectedIndex = 2;
                    ActionInfoGrid.Children.Add(new LoadPluginEditor(this)); // 添加 LoadPlugin 控件到布局中
                    break; // 加载插件
                case ActionType.ExecuteCommand:
                    ChoiceComboBox.SelectedIndex = 3;
                    ActionInfoGrid.Children.Add(new CommandEditor(this));
                    break;
                case ActionType.OpenActionPage:
                    ChoiceComboBox.SelectedIndex = 4;
                    ActionInfoGrid.Children.Add(new ActionPageEditor(this));
                    break;
                case ActionType.TextSnippet:
                    ChoiceComboBox.SelectedIndex = 5;
                    ActionInfoGrid.Children.Add(new TextSnippetEditor(this));
                    break;
                case ActionType.ActionSequence:
                    ChoiceComboBox.SelectedIndex = 6;
                    ActionInfoGrid.Children.Add(new ActionSequenceEditor(this));
                    break;
                default:
                    break; // 其他情况
            }
        }

        // 关闭添加动作窗口
        private void CloseAddWindow(object sender, RoutedEventArgs e) => Close();

        // 管理本地图标
        private void ManageLocalIcons(object sender, RoutedEventArgs e)
        {
            AppPathHelper.EnsureDirectoryExists(AppPathHelper.LocalIconsFolder); // 确保目录存在
            Process.Start(new ProcessStartInfo
            {
                FileName = AppPathHelper.LocalIconsFolder, // 使用AppPathHelper获取路径
                UseShellExecute = true // 使用系统外壳程序打开
            });
        }

        // 修改图标
        private void ModifyImage(object sender, RoutedEventArgs e)
        {

        }

        // 删除图标
        private void DeleteImage(object sender, RoutedEventArgs e)
        {
            SetImageSource(null);
        }

        // 处理选中的应用
        private void OnApplicationSelected(object sender, FindAppsWindow.ApplicationSelectedEventArgs e)
        {
            AppInfo selectedApp = e.SelectedApp; // 获取选中的应用信息
            if (selectedApp != null)
            {
                // 更新控件数据
                TitleTextBox.Text = selectedApp.Name; // 设置标题

                // 设置图标
                SetImageSource(selectedApp.Icon);
                findAppsWindow.ApplicationSelected -= OnApplicationSelected; // 取消事件订阅
            }
        }

        /// <summary>
        /// 保存动作
        /// </summary>
        private void Save()
        {
            if (!SaveButton.IsEnabled) return;
            if (ActionInfoGrid.Children.Count == 0) return;
            if (ActionInfoGrid.Children[0] is not IActionEditor editor) return;
            if (editor is Shortpad.Views.Actions.Editors.LoadPluginEditor pluginEditor && !pluginEditor.IsArgumentValid()) return;
            if (!Shortpad.Services.Actions.ActionEditorValidation.IsReady(editor.GetActionType(), editor.GetLocation()))
                return;

            if (inlineMode)
            {
                InlineResult = new ButtonData
                {
                    ActionUid = InitialActionData?.ActionUid ?? Guid.NewGuid().ToString("N"),
                    ActionType = editor.GetActionType(),
                    Location = editor.GetActionType() is ActionType.ExecuteCommand or ActionType.TextSnippet
                        ? editor.GetLocation() : ButtonManager.ProcessLocation(editor.GetLocation()),
                    Title = TitleTextBox.Text,
                    Description = DescriptionTextBox.Text,
                    ImagePath = ButtonImage.Visibility == Visibility.Visible ? SaveIconToLocal() : "",
                    Data1 = editor.GetData1(), Data2 = editor.GetData2(), Data3 = editor.GetData3()
                };
                DialogResult = true;
                return;
            }

            ActionSaveHelper.SaveAction(
                ButtonID,
                TableName,
                editor,
                TitleTextBox.Text,
                DescriptionTextBox.Text,
                () => ButtonImage.Visibility == Visibility.Visible ? SaveIconToLocal() : "");

            Close();
        }

        /// <summary>
        /// 保存图标到本地
        /// </summary>
        public string SaveIconToLocal()
        {
            // 内置图标保留标识，重新编辑时仍可随主题着色。
            if (!string.IsNullOrEmpty(iconPath) && LegacyIconMap.TryResolve(iconPath, out var mappedIcon)
                && ReferenceEquals(mappedIcon, ButtonImage.Source))
                return iconPath;
            if (LegacyIconMap.TryGetActionDefaultPath(ButtonImage.Source, out string builtInPath))
                return builtInPath;

            // 优先用本地文件路径
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath) && !iconPath.StartsWith("pack://"))
                return iconManager.SaveImageToLocalIcons(iconPath);
            // 其它情况（如pack://、内存图片等），保存ButtonImage.Source
            if (ButtonImage.Source != null)
                return iconManager.SaveIconToFile(ButtonImage.Source);

            return "";
        }

        // 点击保存按钮保存动作
        private void SaveAction(object sender, RoutedEventArgs e) => Save();

        internal void UpdateSaveAvailability(ActionType type, string? location) =>
            SaveButton.IsEnabled = Shortpad.Services.Actions.ActionEditorValidation.IsReady(type, location);

        internal void FitPreviewTitle() => buttonManager.AutoEllipsisTextBlock(ButtonTitle, 70);

        // 更改ButtonName
        private void UpdateTitle(object sender, TextChangedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(TitleTextBox.Text))
            {
                ButtonTitle.Visibility = Visibility.Visible; // 显示标题
                ButtonTitle.Text = TitleTextBox.Text; // 更新标题
                buttonManager.AutoEllipsisTextBlock(ButtonTitle, 70); // 更新按钮名称
            }
            else
                ButtonTitle.Visibility = Visibility.Collapsed; // 隐藏标题
            UpdateTooltip(); // 更新提示文本
        }

        // 更新提示文本
        public void UpdateTooltip()
        {
            string toolTipText = null; // 提示文本
            if (!string.IsNullOrWhiteSpace(TitleTextBox.Text) || !string.IsNullOrWhiteSpace(DescriptionTextBox.Text))
            {
                string name = !string.IsNullOrWhiteSpace(TitleTextBox.Text) ? TitleTextBox.Text : null; // 获取按钮名称
                string usage = !string.IsNullOrWhiteSpace(DescriptionTextBox.Text) ? DescriptionTextBox.Text : null; // 获取按钮用途
                toolTipText = (name + "\n" + usage).Trim('\n'); // 设置按钮提示文本
            } // 如果按钮名称或用途不为空
            ButtonView.ToolTip = string.IsNullOrEmpty(toolTipText) ? null : toolTipText; // 设置按钮提示文本
        }

        // 如果FindAppsWindow或WindowSelectWindow存在，则闪烁窗口并响起提示音
        private void AddWindow_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (findAppsWindow != null)
            {
                SystemSounds.Beep.Play(); // 播放提示音
                findAppsWindow.Focus(); // 设置焦点
            }
            else if (windowSelectWindow != null)
            {
                SystemSounds.Beep.Play(); // 播放提示音
                windowSelectWindow.Focus(); // 设置焦点
            }
        }

        // 选择本地图片
        private void SelectImage(object sender, RoutedEventArgs e)
        {
            SelectImageWindow selectImageWindow = new(); // 创建 SelectImageWindow 实例
            selectImageWindow.ImageConfirmed += OnImageConfirmed; // 订阅 ImageConfirmed 事件
            selectImageWindow.Owner = this; // 设置所有者为当前窗口
            selectImageWindow.ShowDialog(); // 显示为模式对话框
        }

        // 处理选中的窗口
        private void OnWindowSelected(object sender, WindowSelectWindow.WindowSelectedEventArgs e)
        {
            if (!string.IsNullOrEmpty(e.ProcessPath))
            {
                try // 更新控件数据
                {
                    TitleTextBox.Text = Path.GetFileNameWithoutExtension(e.ProcessPath); // 设置标题为进程名
                    // 更新OpenFile控件中的路径
                    if (ActionInfoGrid.Children.Count > 0 && ActionInfoGrid.Children[0] is OpenFileEditor openFile)
                    {
                        openFile.TargetInput.Text = e.ProcessPath; // 设置路径
                        SaveButton.IsEnabled = true; // 启用保存按钮
                    }

                    // 设置图标
                    if (e.ProcessIcon != null)
                    {
                        SetImageSource(e.ProcessIcon);
                    }
                }
                catch { }
                finally
                {
                    // 取消事件订阅并关闭选择窗口
                    if (windowSelectWindow != null)
                    {
                        windowSelectWindow.WindowSelected -= OnWindowSelected;
                        windowSelectWindow = null;
                    }
                }
            }
            this.Activate();
        }

        /// <summary>
        /// 处理选择的图片
        /// </summary>
        private void OnImageConfirmed(object sender, string selectedImagePath)
        {
            if (!string.IsNullOrEmpty(selectedImagePath))
            {
                SetButtonImage(selectedImagePath); // 设置图片源
            }
        }

        // 更新提示文本
        private void UsageTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateTooltip(); // 更新提示文本
        }

        // 下拉框选项改变时，执行对应命令
        private void ChoiceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (isLoading) return; // 如果正在加载，则不执行命令
            SaveButton.IsEnabled = false;
            ActionInfoGrid.Children.Clear(); // 清除子控件
            SetAddWindowChild(); // 设置子控件
            SetDefaultImage(); // 设置默认图标
        }

        // 设置子控件
        public void SetAddWindowChild()
        {
            switch (ChoiceComboBox.SelectedIndex)
            {
                case 0:
                    ActionInfoGrid.Children.Add(new OpenFileEditor(this)); // 添加控件
                    break; // 编辑动作
                case 1:
                    ActionInfoGrid.Children.Add(new OpenWebsiteEditor(this)); // 添加控件
                    break; // 选择应用程序
                case 2:
                    ActionInfoGrid.Children.Add(new LoadPluginEditor(this)); // 添加 LoadPlugin 控件到布局中
                    break; // 加载插件
                case 3:
                    ActionInfoGrid.Children.Add(new CommandEditor(this));
                    break;
                case 4:
                    ActionInfoGrid.Children.Add(new ActionPageEditor(this));
                    break;
                case 5:
                    ActionInfoGrid.Children.Add(new TextSnippetEditor(this));
                    break;
                case 6:
                    ActionInfoGrid.Children.Add(new ActionSequenceEditor(this));
                    break;
                default:
                    {
                        var toast = new ToastManager(); // 创建 ToastManager 实例
                        toast.Show("功能开发中，敬请期待！", ToastType.Common); // 显示提示消息
                    }
                    break; // 其他情况
            }
        }

        internal void SetImageSource(ImageSource? source)
        {
            WpfAnimatedGif.ImageBehavior.SetAnimatedSource(ButtonImage, null);
            iconPath = null;
            ButtonImage.Source = source;
            ButtonImage.Visibility = source is null ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// 根据图片路径设置 ButtonImage，支持 SVG、GIF 动图等格式
        /// </summary>
        public void SetButtonImage(string imagePath)
        {
            try
            {
                ButtonImage.Visibility = Visibility.Visible; // 显示图标
                // 旧版内置 PNG 路径已迁移为原生矢量图标，编辑历史动作时直接解析到矢量资源
                if (LegacyIconMap.TryResolve(imagePath, out var legacyIcon))
                {
                    WpfAnimatedGif.ImageBehavior.SetAnimatedSource(ButtonImage, null);
                    ButtonImage.Source = legacyIcon;
                    this.iconPath = imagePath;
                    return;
                }

                string ext = Path.GetExtension(imagePath).ToLower(); // 获取文件扩展名
                if (ext == ".svg") // 如果扩展名是SVG
                {
                    ButtonImage.Source = IconManager.LoadSvgToBitmapImage(imagePath); // 加载SVG图片
                }
                else // 如果扩展名不是SVG
                {
                    var bitmap = new BitmapImage(new Uri(imagePath)); // 创建 BitmapImage 实例
                    WpfAnimatedGif.ImageBehavior.SetAnimatedSource(ButtonImage, bitmap); // 设置动画源
                }
                this.iconPath = imagePath; // 同步iconPath为当前图片路径
            }
            catch
            {
                HandleImageLoadError(); // 错误处理
            }
        }

        /*
        /// <summary>
        /// 专门加载插件模块图标的方法
        /// </summary>
        /// <param name="module">插件模块</param>
        public void SetPluginModuleImage(IPluginModule module)
        {
            try
            {
                if (module?.IconData == null || module.IconData.Length == 0)
                {
                    return;
                }

                ButtonImage.Visibility = Visibility.Visible;

                // 直接加载位图格式的图标
                var bitmap = new BitmapImage();
                using (var stream = new MemoryStream(module.IconData))
                {
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                }
                ButtonImage.Source = bitmap;
            }
            catch (Exception ex)
            {
                HandleImageLoadError();
            }
        }
         */

        // 错误处理逻辑
        private void HandleImageLoadError()
        {
            ButtonImage.Visibility = Visibility.Collapsed;
            var toast = new ToastManager();
            toast.Show("图片加载失败", ToastType.Error);
        }

        // 根据选择的选项设置默认图标
        private void SetDefaultImage()
        {
            ButtonImage.Source = null; // 清空图标
            switch (ChoiceComboBox.SelectedIndex)
            {
                case 0:
                    SetDefaultVectorImage(LucideIcons.FilePlay);
                    break;
                case 1:
                    SetDefaultVectorImage(LucideIcons.Link);
                    break;
                case 2:
                    SetDefaultVectorImage(LucideIcons.Puzzle);
                    break;
                case 3:
                    SetDefaultVectorImage(LucideIcons.SquareTerminal);
                    break;
                case 4:
                    SetDefaultVectorImage(LucideIcons.LayoutGrid);
                    break;
                case 5:
                    SetDefaultVectorImage(LucideIcons.ClipboardList);
                    break;
                case 6:
                    SetDefaultVectorImage(LucideIcons.Workflow);
                    break;
                default:
                    SetButtonImage(DEFAULT_IMAGE_PATH);
                    break;
            }
        }

        private void SetDefaultVectorImage(ImageSource source)
        {
            iconPath = null;
            WpfAnimatedGif.ImageBehavior.SetAnimatedSource(ButtonImage, null);
            ButtonImage.Visibility = Visibility.Visible;
            ButtonImage.Source = source;
        }

        // 设置ButtonView的背景色
        private void SetButtonViewBackground() => ButtonView.Background = (Brush)new BrushConverter().ConvertFromString(_appearance.ActionButtonColor);

        // 鼠标移入时变色
        private void ButtonView_MouseEnter(object sender, MouseEventArgs e) => ButtonView.Background = (Brush)new BrushConverter().ConvertFromString(_appearance.ActionButtonMouseOverColor);

        // 鼠标移出时还原
        private void ButtonView_MouseLeave(object sender, MouseEventArgs e) => SetButtonViewBackground();

        // 关闭窗口前，释放资源
        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e); // 调用基类的 OnClosed 方法

            if (findAppsWindow != null)
            {
                findAppsWindow.ApplicationSelected -= OnApplicationSelected; // 取消事件订阅
                findAppsWindow = null; // 清理静态引用
            }
            
            if (windowSelectWindow != null)
            {
                windowSelectWindow.WindowSelected -= OnWindowSelected; // 取消事件订阅
                windowSelectWindow.Close(); // 关闭选择窗口
                windowSelectWindow = null; // 清理静态引用
            }
            iconPath = null;
        }
    }
}
