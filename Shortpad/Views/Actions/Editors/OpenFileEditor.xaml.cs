using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using Shortpad.Windows.MainWindows;
using Shortpad.Windows.AddWindows;
using Shortpad.Contracts.Models;
using System.Windows.Controls;
using File = System.IO.File;
using System.Windows.Media;
using IWshRuntimeLibrary;
using Shortpad.Managers;
using System.Windows;
using Shortpad.Models;
using WpfAnimatedGif;
using System.Text;
using System.IO;

namespace Shortpad.Views.Actions.Editors
{
    /// <summary>
    /// OpenFileEditor 控件用于处理文件、应用程序和文件夹的选择和打开
    /// </summary>
    public partial class OpenFileEditor : UserControl, IActionEditor
    {
        #region 字段

        private Shortpad.Windows.AddWindows.AddActionWindow _addWindow; // AddWindow 的引用
        private readonly IconManager _iconManager = new(); // 图标管理器接口
        private bool _wasConvertLnkButtonVisible = false; // 转换lnk按钮之前的可见性状态
        public FindAppsWindow findAppsWindow; // FindAppsWindow 的引用
        private bool isLoading = true; // 是否正在加载
        private IReadOnlyList<FileTarget> targets = [];

        #region IActionEditor
        public ActionType GetActionType() => DetermineActionType();
        public string GetLocation()
        {
            if (string.IsNullOrWhiteSpace(TargetInput.Text)) return "";
            if (targets.Count == 0) return TargetInput.Text;
            var current = targets.ToArray();
            current[0] = current[0] with { Path = TargetInput.Text.Trim() };
            return FileTargets.Encode(current);
        }
        public string GetData1() => (RunasAdministrator.IsChecked == true).ToString();
        public string GetData2() => (TryToOpenExitingWindow.IsChecked == true).ToString();
        public string GetData3() => (WindowStateComboBox.SelectedIndex != -1
            ? WindowStateComboBox.SelectedIndex : 0).ToString();
        #endregion

        #endregion

        #region 构造函数

        public OpenFileEditor(Shortpad.Windows.AddWindows.AddActionWindow addWindow)
        {
            _addWindow = addWindow; // 保存 AddWindow 的引用
            InitializeComponent();
        }

        #endregion

        #region 事件处理

        // UI 加载完成后执行
        private void OpenFile_Loaded(object sender, RoutedEventArgs e)
        {
            ExecuteChoiceAction(); // 根据上个窗口数据执行对应命令
            isLoading = false; // 加载完成
            UpdateConvertLnkButtonVisibility(); // 加载后重新计算布局，确保转换按钮留出空间
        }

        // 选择本地应用
        private void ChooseApplications(object sender, RoutedEventArgs e)
        {
            findAppsWindow = new() { Owner = _addWindow }; // 创建 FindAppsWindow 实例，并设置所有者为当前窗口
            var window = findAppsWindow;
            window.ApplicationSelected += OnApplicationSelected;
            try { window.ShowDialog(); }
            finally
            {
                window.ApplicationSelected -= OnApplicationSelected;
                findAppsWindow = null;
            }
        }

        // 处理选中的应用
        private void OnApplicationSelected(object sender, FindAppsWindow.ApplicationSelectedEventArgs e)
        {
            AppInfo selectedApp = e.SelectedApp; // 获取选中的应用信息
            if (selectedApp != null)
            {
                UpdateUIWithAppInfo(selectedApp); // 更新UI
            }
        }

        /// <summary>
        /// 更新UI
        /// </summary>
        /// <param name="appInfo">应用信息</param>
        private void UpdateUIWithAppInfo(AppInfo appInfo)
        {
            _addWindow.TitleTextBox.Text = appInfo.Name; // 设置标题
            TargetInput.Text = appInfo.Location; // 设置地址
            if (appInfo.Icon != null)
            {
                _addWindow.ButtonImage.Source = appInfo.Icon; // 设置图标
                _addWindow.ButtonImage.Visibility = Visibility.Visible; // 显示图标
            }
        }

        // 选择打开程序
        public void ChooseProcess(object sender, RoutedEventArgs e)
        {
            var openFileDialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "任意文件(*.*)|*.*|可执行程序(*.exe)|*.exe", // 设置文件类型过滤器
                DereferenceLinks = false
            };
            if (openFileDialog.ShowDialog() == true) // 检查用户是否点击了"确定"
            {
                string fileName = Path.GetFileNameWithoutExtension(openFileDialog.FileName); // 获取文件名
                UpdateUIWithFileInfo(openFileDialog.FileName, fileName); // 更新UI
            }
        }

        /// <summary>
        /// 更新UI
        /// </summary>
        /// <param name="filePath">文件路径</param>
        /// <param name="fileName">文件名</param>
        private void UpdateUIWithFileInfo(string filePath, string fileName)
        {
            TargetInput.Text = filePath; // 设置地址
            if(string.IsNullOrEmpty(_addWindow.TitleTextBox.Text)) // 如果标题为空
            {
                _addWindow.TitleTextBox.Text = fileName; // 设置标题
                _addWindow.ButtonTitle.Text = fileName; // 设置按钮标题
            }
            _addWindow.FitPreviewTitle();
            SetIconFromPath(filePath); // 设置图标
        }

        // 选择打开文件夹
        private void ChooseFolder(object sender, RoutedEventArgs e)
        {
            using System.Windows.Forms.FolderBrowserDialog folderDialog = new(); // 创建文件夹选择对话框
            if (folderDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                ProcessSelectedFolder(folderDialog.SelectedPath); // 处理选中的文件夹
            }
        }

        /// <summary>
        /// 处理选中的文件夹
        /// </summary>
        /// <param name="folderPath">文件夹路径</param> 
        private void ProcessSelectedFolder(string folderPath)
        {
            TargetInput.Text = folderPath; // 设置地址
            _addWindow.TitleTextBox.Text = Path.GetFileName(folderPath); // 设置标题
            SetIconFromPath(folderPath); // 设置图标
        }

        /// <summary>
        /// 复制地址
        /// </summary>
        private void CopyLocation(object sender, RoutedEventArgs e)
        {
            string clipboardText;
            try { clipboardText = System.Windows.Clipboard.GetText(); }
            catch (ExternalException)
            {
                new ToastManager().Show("无法读取剪贴板，请稍后重试。", ToastType.Warning);
                return;
            }
            string processedLocation = ButtonManager.ProcessLocation(clipboardText); // 处理地址
            ProcessLocationFromClipboard(processedLocation); // 处理剪贴板中的地址
            TargetInput.IsMenuOpen = false; // 关闭弹出菜单
        }

        /// <summary>
        /// 重新提取文件图标
        /// </summary>
        private void ReGetFileIcon(object sender, RoutedEventArgs e)
        {
            SetIconFromPath(TargetInput.Text); // 设置图标
            TargetInput.IsMenuOpen = false; // 关闭弹出菜单
        }

        /// <summary>
        /// 处理剪贴板中的地址
        /// </summary>
        /// <param name="location">地址</param>
        private void ProcessLocationFromClipboard(string location)
        {
            TargetInput.Text = location; // 设置地址
            SetIconFromPath(location); // 设置图标
            if (string.IsNullOrWhiteSpace(_addWindow.TitleTextBox.Text))
                _addWindow.TitleTextBox.Text = Directory.Exists(location)
                    ? Path.GetFileName(location) // 如果是文件夹，则设置为文件夹名
                    : Path.GetFileNameWithoutExtension(location); // 否则设置为文件名
        }

        // 如果地址栏不为空，则启用保存按钮
        private void LocationTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (InvalidTargetsHint != null && !string.IsNullOrWhiteSpace(TargetInput.Text))
                InvalidTargetsHint.Visibility = Visibility.Collapsed;
            _addWindow.UpdateSaveAvailability(ActionType.OpenFile, TargetInput.Text);
            UpdateConvertLnkButtonVisibility();
        }

        private void ManageTargetsClick(object sender, RoutedEventArgs e)
        {
            var current = targets.Count == 0 ? new[] { new FileTarget(TargetInput.Text ?? "") } : targets.ToArray();
            if (current.Length > 0) current[0] = current[0] with { Path = TargetInput.Text ?? "" };
            var dialog = new FileTargetsWindow(current) { Owner = _addWindow };
            if (dialog.ShowDialog() != true) return;
            targets = dialog.Targets;
            TargetInput.Text = targets[0].Path;
            _addWindow.UpdateSaveAvailability(ActionType.OpenFile, TargetInput.Text);
        }

        // 移除控件清理资源
        private void OpenFile_Unloaded(object sender, RoutedEventArgs e)
        {
            CleanupResources();
        }

        /// <summary>
        /// 转换lnk按钮点击事件处理
        /// </summary>
        private void ConvertLnkButton_Click(object sender, RoutedEventArgs e)
        {
            string lnkPath = TargetInput.Text?.Trim();
            if (string.IsNullOrWhiteSpace(lnkPath))
                return;

            // 普通文件/文件夹快捷方式
            string targetPath = GetLnkTargetPath(lnkPath, out string arguments);
            if (!string.IsNullOrEmpty(targetPath))
            {
                if (IsUriProtocol(targetPath))
                {
                    // 如果目标是 URI 协议，直接拼接参数
                    TargetInput.Text = string.IsNullOrWhiteSpace(arguments)
                        ? targetPath
                        : $"{targetPath} {arguments.Trim()}";
                }
                else
                {
                    // 判断路径是否包含空格且没有引号，如果有则加上引号，防止命令行解析错误
                    string quotedTarget = targetPath.Contains(" ") && !targetPath.StartsWith("\"")
                        ? $"\"{targetPath}\""
                        : targetPath;

                    // 拼接启动参数
                    TargetInput.Text = string.IsNullOrWhiteSpace(arguments)
                        ? quotedTarget
                        : $"{quotedTarget} {arguments.Trim()}";
                }
                return;
            }

            // Internet 快捷方式(URI 协议)
            string url = GetInternetShortcutUrl(lnkPath);
            if (!string.IsNullOrEmpty(url))
            {
                TargetInput.Text = url;
                return;
            }

            // 兜底: 从 Arguments 里抠 URI
            string uriCommand = GetLnkUriCommand(lnkPath);
            if (!string.IsNullOrEmpty(uriCommand))
            {
                TargetInput.Text = uriCommand;
                return;
            }

            var toast = new ToastManager();
            toast.Show("无法解析快捷方式目标!", ToastType.Error);
        }

        /// <summary>
        /// 获取lnk文件的目标路径及启动参数
        /// </summary>
        /// <param name="lnkFilePath">lnk文件路径</param>
        /// <param name="arguments">输出参数：启动参数</param>
        private string GetLnkTargetPath(string lnkFilePath, out string arguments)
        {
            arguments = string.Empty;
            if (string.IsNullOrEmpty(lnkFilePath) || !File.Exists(lnkFilePath))
                return null;

            IWshShortcut shortcut = null;
            WshShell shell = null;
            try
            {
                shell = new WshShell();
                shortcut = (IWshShortcut)shell.CreateShortcut(lnkFilePath);
                string targetPath = shortcut.TargetPath;
                arguments = shortcut.Arguments ?? string.Empty; // 获取启动参数
                return string.IsNullOrEmpty(targetPath) ? null : targetPath;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (shortcut != null) Marshal.ReleaseComObject(shortcut);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }

        #endregion

        #region 业务逻辑

        // 根据上个窗口数据执行对应命令
        private void ExecuteChoiceAction()
        {
            switch (_addWindow.Choice) // 根据选择执行对应命令
            {
                case 0:
                    LoadButtonInformation(); // 编辑动作，加载动作信息
                    break;
                case 1:
                    ChooseApplications(null, null); // 选择本地应用
                    break;
                case 2:
                    ChooseProcess(null, null); // 选择打开程序
                    break;
                case 3:
                    ChooseFolder(null, null); // 选择文件夹
                    break;
            }
        }

        // 编辑动作 加载动作信息
        private void LoadButtonInformation()
        {
            var buttonData = _addWindow.InitialActionData;
            if (buttonData?.ActionType == null || !LoadButtonInfoActionTypes.Contains(buttonData.ActionType.Value)) return;
            SetButtonTitleAndLocation(buttonData); // 设置标题和地址
            SetButtonImageSafe(buttonData.ImagePath); // 设置图标
            SetOtherOptions(buttonData); // 设置其他选项
        }

        /// <summary>
        /// 加载动作信息
        /// </summary>
        private static readonly HashSet<ActionType> LoadButtonInfoActionTypes = new()
        {
            ActionType.OpenFile,
            ActionType.OpenUwpApp,
            ActionType.OpenUri
        }; // 将来新增的文件相关动作类型可以在这里添加

        /// <summary>
        /// 设置标题和地址栏
        /// </summary>
        private void SetButtonTitleAndLocation(ButtonData buttonData)
        {
            if (!string.IsNullOrWhiteSpace(buttonData.Title))
            {
                _addWindow.ButtonTitle.Visibility = Visibility.Visible; // 显示按钮标题
                _addWindow.ButtonTitle.Text = buttonData.Title; // 设置按钮标题
            }
            _addWindow.TitleTextBox.Text = buttonData.Title; // 设置标题
            if (buttonData.ActionType == ActionType.OpenFile)
            {
                if (!FileTargets.TryDecode(buttonData.Location, out targets))
                {
                    TargetInput.Text = "";
                    InvalidTargetsHint.Visibility = Visibility.Visible;
                    return;
                }
                TargetInput.Text = targets.Count > 0 ? targets[0].Path : "";
            }
            else
            {
                targets = [];
                TargetInput.Text = buttonData.Location;
            }
        }

        /// <summary>
        /// 安全设置图标（带异常处理）
        /// </summary>
        private void SetButtonImageSafe(string imagePath)
        {
            if (!string.IsNullOrEmpty(imagePath))
            {
                _addWindow.SetButtonImage(imagePath);
            }
        }

        /// <summary>
        /// 设置其他选项（如复选框、下拉框、描述等）
        /// </summary>
        private void SetOtherOptions(ButtonData buttonData)
        {
            RunasAdministrator.IsChecked = buttonData.Data1 == "True"; // 设置运行方式
            TryToOpenExitingWindow.IsChecked = buttonData.Data2 == "True"; // 设置是否尝试打开已存在的窗口
            WindowStateComboBox.SelectedIndex = Shortpad.Services.Actions.ActionEditorValidation.ReadSelectionIndex(buttonData.Data3, WindowStateComboBox.Items.Count); // 设置窗口状态
            _addWindow.DescriptionTextBox.Text = buttonData.Description; // 设置描述
            _addWindow.UpdateTooltip(); // 更新提示文本
        }

        #endregion

        #region 辅助方法

        /// <summary>
        /// 根据路径设置图标
        /// </summary>
        private void SetIconFromPath(string path)
        {
            string cachedIconPath = _iconManager.CheckCachedIcon(path); // 检查缓存图标
            if (!string.IsNullOrEmpty(cachedIconPath))
            {
                _addWindow.SetButtonImage(cachedIconPath); // 设置图标
            }
            else
            {
                ImageSource iconSource = IconManager.GetIcon(path); // 获取图标
                if (iconSource != null)
                {
                    _addWindow.ButtonImage.Source = iconSource; // 设置图标
                    _addWindow.ButtonImage.Visibility = Visibility.Visible; // 显示图标
                    _addWindow.iconPath = ""; // 清空旧的图标路径，保证保存时从当前图像源导出
                }
                else
                {
                    var toast = new ToastManager(); // 创建 ToastManager 实例
                    toast.Show("图标提取失败!", ToastType.Error); // 显示错误提示
                }
            }
        }

        /// <summary>
        /// 确定动作类型
        /// </summary>
        private ActionType DetermineActionType()
        {
            string location = TargetInput.Text?.Trim() ?? string.Empty;
            if (targets.Count > 1 || targets.Any(t => !string.IsNullOrEmpty(t.Arguments) || !string.IsNullOrEmpty(t.WorkingDirectory)))
                return ActionType.OpenFile;

            // 0. URI 协议命令优先：weixin://、steam://、ms-settings:// 等
            if (IsUriProtocol(location))
                return ActionType.OpenUri;

            // 2. 系统命令 / Shell 命名空间 / 窗口句柄
            if (IsSystemCommand(location) ||
                IsShellNamespacePath(location) ||
                location.StartsWith("hwnd:", StringComparison.OrdinalIgnoreCase))
            {
                return ActionType.OpenFile;
            }

            // 3. 普通本地路径 (提取实际路径部分，避免被启动参数干扰)
            string checkPath = location;
            if (checkPath.StartsWith("\""))
            {
                // 有引号包裹，取第一个引号对的内容
                int endQuote = checkPath.IndexOf('"', 1);
                if (endQuote > 0) checkPath = checkPath.Substring(1, endQuote - 1);
            }
            else if (checkPath.Length > 2 && checkPath[1] == ':')
            {
                // 无引号但有空格且是盘符开头，尝试截取到 .exe 为止
                int exeIndex = checkPath.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exeIndex > 0) checkPath = checkPath.Substring(0, exeIndex + 4);
                else
                {
                    int spaceIndex = checkPath.IndexOf(' ');
                    if (spaceIndex > 0) checkPath = checkPath.Substring(0, spaceIndex);
                }
            }

            const string pattern = @"^[A-Za-z]:\\(?:[^\\/:*?""<>|\r\n]+\\)*[^\\/:*?""<>|\r\n]*$";
            bool isValidPath = Regex.IsMatch(checkPath, pattern);
            return isValidPath ? ActionType.OpenFile : ActionType.OpenUwpApp;
        }

        /// <summary>
        /// 是否为系统命令（如 syscmd:controlpanel）
        /// </summary>
        private bool IsSystemCommand(string location)
        {
            return !string.IsNullOrWhiteSpace(location) &&
                   location.StartsWith("syscmd:", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 是否为 Shell 命名空间路径（如 shell:::{CLSID}，用于控制面板等系统位置）
        /// </summary>
        private bool IsShellNamespacePath(string location)
        {
            return !string.IsNullOrWhiteSpace(location) &&
                   location.StartsWith("shell:::", StringComparison.OrdinalIgnoreCase);
        }

        // 清理资源
        private void CleanupResources()
        {
            if (findAppsWindow != null)
            {
                findAppsWindow.ApplicationSelected -= OnApplicationSelected;
                findAppsWindow = null;
            }

            // 重置UI控件状态
            TargetInput.Text = "";
            WindowStateComboBox.SelectedIndex = -1;
            RunasAdministrator.IsChecked = false;
            TryToOpenExitingWindow.IsChecked = false;
            _wasConvertLnkButtonVisible = false; // 重置按钮可见性状态

            // 清空引用
            _addWindow = null;
        }

        /// <summary>
        /// 更新转换lnk按钮的可见性
        /// </summary>
        private void UpdateConvertLnkButtonVisibility()
        {
            string text = TargetInput.Text?.Trim();
            bool shouldBeVisible = false;
            if (!string.IsNullOrWhiteSpace(text))
            {
                if (text.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) // 检查是否为lnk文件路径
                {
                    shouldBeVisible = File.Exists(text); // 只要是.lnk文件且存在就显示转换按钮
                }
            }

            // 确定新的可见性状态
            Visibility newVisibility = shouldBeVisible ? Visibility.Visible : Visibility.Collapsed;
            bool isNowVisible = newVisibility == Visibility.Visible;

            // 检测可见性变化并调整布局
            ConvertLnkButton.Visibility = newVisibility; // 设置按钮可见性

            // 加载期间不更新布局状态，防止后续计算失效
            if (isLoading) return;
            if (_wasConvertLnkButtonVisible != isNowVisible)
            {
                _wasConvertLnkButtonVisible = isNowVisible; // 更新状态
            }
        }

        /// <summary>
        /// 获取lnk文件的目标路径
        /// </summary>
        private string GetLnkTargetPath(string lnkFilePath)
        {
            if (string.IsNullOrEmpty(lnkFilePath) || !File.Exists(lnkFilePath))
                return null;

            IWshShortcut shortcut = null;
            WshShell shell = null;
            try
            {
                shell = new WshShell();
                shortcut = (IWshShortcut)shell.CreateShortcut(lnkFilePath);
                string targetPath = shortcut.TargetPath;
                return string.IsNullOrEmpty(targetPath) ? null : targetPath;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (shortcut != null) Marshal.ReleaseComObject(shortcut);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }

        /// <summary>
        /// 获取lnk文件中的URI协议命令
        /// </summary>
        private string GetLnkUriCommand(string lnkFilePath)
        {
            if (string.IsNullOrEmpty(lnkFilePath) || !File.Exists(lnkFilePath))
                return null;

            IWshShortcut shortcut = null;
            WshShell shell = null;
            try
            {
                shell = new WshShell();
                shortcut = (IWshShortcut)shell.CreateShortcut(lnkFilePath);

                string arguments = shortcut.Arguments?.Trim();
                string targetPath = shortcut.TargetPath?.Trim();

                // 情况1：TargetPath 本身就是 URI 协议，如 steam://xxx
                if (!string.IsNullOrWhiteSpace(targetPath) &&
                    IsUriProtocol(targetPath))
                {
                    return string.IsNullOrWhiteSpace(arguments)
                        ? targetPath
                        : $"{targetPath} {arguments}";
                }

                // 情况2：Arguments 中包含 URI 协议命令，如 "steam://rungameid/123"
                if (!string.IsNullOrWhiteSpace(arguments))
                {
                    string uri = ExtractUriFromArguments(arguments);
                    if (!string.IsNullOrEmpty(uri))
                        return uri;
                }

                return null;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (shortcut != null) Marshal.ReleaseComObject(shortcut);
                if (shell != null) Marshal.ReleaseComObject(shell);
            }
        }

        /// <summary>
        /// 判断字符串是否为URI协议
        /// </summary>
        private bool IsUriProtocol(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return false;

            return Regex.IsMatch(value.Trim(), @"^[a-zA-Z][a-zA-Z0-9+.-]*://");
        }

        /// <summary>
        /// 从参数中提取URI协议命令
        /// </summary>
        private string ExtractUriFromArguments(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments))
                return null;

            // 匹配 xxx://... 形式的 URI，允许后面带参数
            Match match = Regex.Match(arguments, @"[a-zA-Z][a-zA-Z0-9+.-]*://[^\s""']+");
            return match.Success ? match.Value : null;
        }

        /// <summary>
        /// 读取 Internet 快捷方式中的目标 URL
        /// 说明：.lnk 中字符串以 UTF-16LE 明文存储，直接扫描字节流即可，避免 COM 互操作的不确定性
        /// </summary>
        private string GetInternetShortcutUrl(string lnkFilePath)
        {
            if (string.IsNullOrEmpty(lnkFilePath) || !File.Exists(lnkFilePath))
                return null;

            try
            {
                byte[] bytes = File.ReadAllBytes(lnkFilePath);

                // .lnk 中 URL 通常以 UTF-16LE 存储
                string text = Encoding.Unicode.GetString(bytes);
                string url = MatchUriInText(text);
                if (!string.IsNullOrEmpty(url))
                    return url;

                // 兜底：ASCII 编码
                text = Encoding.ASCII.GetString(bytes);
                return MatchUriInText(text);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 从文本中匹配 URI 协议命令(如 weixin://...、steam://...、ms-settings://...)
        /// </summary>
        private static string MatchUriInText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return null;

            // 匹配 <协议>://<非空白/非控制字符/非引号/非反斜杠> 的内容
            var match = Regex.Match(
                text,
                @"[a-zA-Z][a-zA-Z0-9+.\-]*://[^\s\u0000-\u001F""'<>\\]{1,2048}");

            return match.Success ? match.Value : null;
        }

        #endregion
    }
}
