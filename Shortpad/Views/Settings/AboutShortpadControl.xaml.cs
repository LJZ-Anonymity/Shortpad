using Shortpad.Database.SettingRepositories;
using System.Text.RegularExpressions;
using Shortpad.Windows.MainWindows;
using Shortpad.Helpers.Platform;
using Shortpad.Contracts.Models;
using System.Windows.Resources;
using System.Windows.Controls;
using Shortpad.Helpers.Common;
using Shortpad.Database.Core;
using System.Windows.Input;
using System.Diagnostics;
using Shortpad.Managers;
using System.Text.Json;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using System.Text;
using System.IO;
using Shortpad.Services.Updates;
using Shortpad.Windows.ToolWindows;

namespace Shortpad.Views.Settings
{
    public partial class AboutShortpadControl : UserControl
    {
        private WeakReference<Shortpad.Windows.MainWindows.SettingWindow> weakSettingWindow; // 弱引用设置窗口
        SettingManager settingManager; // 读取设置的管理器

        private readonly DispatcherTimer _usageTimer = new() { Interval = TimeSpan.FromSeconds(1) };
        private DateTime _usageLoadedAt;
        private double _usageAtLoad;

        public AboutShortpadControl(Shortpad.Windows.MainWindows.SettingWindow settingWindow)
        {
            InitializeComponent();
            _usageTimer.Tick += (_, _) => RefreshUsageTime();
            
            // 注册编码提供程序，支持GBK等中文编码
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            
            settingManager = settingWindow._settingManager; // 创建设置管理器
            weakSettingWindow = new(settingWindow); // 保存设置窗口
            VersionLabel.Text = $"版本：{VersionHelper.CurrentVersion}"; // 加载版本信息

            RefreshPathsAndEnsureDirectories(); // 初始化路径与目录
        }

        // 基础设置-关于Shortpad-关于Shortpad
        private void AboutShortpadButton_Click(object sender, RoutedEventArgs e)
        {
            settingManager.SetGridVisible(AboutShortpadButtonGrid, MainGrid); // 设置Grid可见性
            if (weakSettingWindow.TryGetTarget(out var window)) window.NotifyAboutSection(false);
        }

        private void OpenUpdateHistory(object sender, RoutedEventArgs e)
        {
            var window = new UpdateHistoryWindow { Owner = Window.GetWindow(this) };
            window.ShowDialog();
        }

        private async void CheckUpdate(object sender, RoutedEventArgs e)
        {
            CheckUpdateButton.IsEnabled = false;
            UpdateStatus.Text = "正在检查更新…";
            try { UpdateStatus.Text = (await UpdateService.Current.CheckAsync()).Message; }
            finally { CheckUpdateButton.IsEnabled = true; }
        }

        private void AutomaticUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (!UpdateService.Current.SetAutomatic(AutomaticUpdate.IsChecked == true))
            {
                AutomaticUpdate.IsChecked = UpdateService.Current.Automatic;
                UpdateStatus.Text = "无法保存自动检查设置。";
            }
        }

        private void UpdateStatusChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(() => UpdateStatusChanged(sender, e));
                return;
            }
            if (e.PropertyName == nameof(UpdateService.Result))
                UpdateStatus.Text = UpdateService.Current.Result?.Message ?? "";
        }

        /// <summary>
        /// 在默认浏览器中打开URL
        /// </summary>
        /// <param name="url"> URL </param>
        private void OpenUrlInDefaultBrowser(string url)
        {
            var actionManager = new ActionManager(); // 创建 ActionManager 的实例
            actionManager.OpenUrl(url); // 在默认浏览器中打开URL
        }

        // 前往图标网站www.iconfont.cn
        private void www_iconfont_cn_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            OpenUrlInDefaultBrowser("https://www.iconfont.cn"); // 在默认浏览器中打开URL
        }

        // 前往图标网站icons8.com
        private void icons8_com_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            OpenUrlInDefaultBrowser("https://icons8.com/"); // 在默认浏览器中打开URL
        }

        // 前往图标网站fontawesome.com
        private void fontawesome_com_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            OpenUrlInDefaultBrowser("https://fontawesome.com/"); // 在默认浏览器中打开URL
        }

        // 前往icon11社区图标库
        private void icon11_community_github_io_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            OpenUrlInDefaultBrowser("https://icon11-community.github.io/icons/"); // 在默认浏览器中打开URL
        }

        // BUG反馈、需求
        private void FeedBack_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            OpenUrlInDefaultBrowser("https://github.com/LJZ-Anonymity/Shortpad/issues"); // 在默认浏览器中打开URL
        }

        // 基础设置-关于Shortpad-隐私声明
        public void Privacy_StatementButton_Click(object sender, RoutedEventArgs e)
        {
            settingManager.SetGridVisible(Privacy_StatementButtonGrid, MainGrid); // 设置Grid可见性
            Privacy_StatementButton.IsChecked = true;
            if (weakSettingWindow.TryGetTarget(out var window)) window.NotifyAboutSection(true);
        }

        /// <summary>
        /// 打开指定文件夹
        /// </summary>
        /// <param name="folderPath"> 文件夹路径 </param>
        private void OpenFolder(string folderPath)
        {
            if (!Directory.Exists(folderPath))
            {
                Directory.CreateDirectory(folderPath);
            }
            Process.Start(new ProcessStartInfo(folderPath) { UseShellExecute = true });
        }

        // 前往程序数据根目录
        private void RootFolderPath_MouseDown(object sender, MouseButtonEventArgs e)
        {
            OpenFolder(AppPathHelper.AppDataRoot);
        }

        // 前往程序数据库目录
        private void DatabaseFolderPath_MouseDown(object sender, MouseButtonEventArgs e)
        {
            OpenFolder(AppPathHelper.DatabaseFolder);
        }

        // 前往程序图标目录
        private void LocalIconsFolderPath_MouseDown(object sender, MouseButtonEventArgs e)
        {
            OpenFolder(AppPathHelper.LocalIconsFolder);
        }

        // 备份数据
        private void BackupDataButton_Click(object sender, RoutedEventArgs e)
        {
            using var folderDialog = new System.Windows.Forms.FolderBrowserDialog() { Description = "选择备份路径", UseDescriptionForTitle = true };
            if (folderDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                string folderPath = folderDialog.SelectedPath;
                string sourceFolderPath = AppPathHelper.AppDataRoot;
                string backupFolderPath = Path.Combine(folderPath, "ShortpadData");
                var toast = new ToastManager();
                try
                {
                    EnsureSeparateFolders(sourceFolderPath, backupFolderPath);
                    CopyFolder(sourceFolderPath, backupFolderPath);
                    toast.Show("操作完成！", ToastType.Success);
                    OpenFolder(folderPath);
                }
                catch (Exception ex) { toast.Show("备份失败：" + ex.Message, ToastType.Error); }
            }
        }

        // 导出带版本与校验的配置备份
        private async void ExportConfigButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "导出配置",
                Filter = "Shortpad 配置备份 (*.spbackup)|*.spbackup",
                DefaultExt = ".spbackup",
                AddExtension = true,
                FileName = $"Shortpad-config-{DateTime.Now:yyyyMMdd-HHmmss}.spbackup"
            };
            if (dialog.ShowDialog() != true) return;

            SetConfigButtonsEnabled(false);
            try
            {
                string archivePath = dialog.FileName;
                var manifest = await Task.Run(() =>
                    ConfigArchiveService.Export(archivePath, AppPathHelper.AppDataRoot, VersionHelper.CurrentVersion));
                new ToastManager().Show($"配置已导出（{manifest.Files.Count} 个文件）", ToastType.Success);
            }
            catch (Exception ex)
            {
                AppLog.Error("导出配置失败", ex);
                new ToastManager().Show("导出配置失败！", ToastType.Error);
                MessageBox.Show($"导出配置失败：\n{ex.Message}", "导出配置", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetConfigButtonsEnabled(true);
            }
        }

        // 导入配置备份：先校验并暂存，确认后下次启动替换数据目录
        private async void ImportConfigButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "导入配置",
                Filter = "Shortpad 配置备份 (*.spbackup)|*.spbackup|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog() != true) return;

            ConfigArchiveService.PendingConfigImport? pending = null;
            SetConfigButtonsEnabled(false);
            try
            {
                string archivePath = dialog.FileName;
                pending = await Task.Run(() => ConfigArchiveService.PrepareImport(archivePath, AppPathHelper.AppDataRoot));
                var manifest = pending.Manifest;
                var answer = MessageBox.Show(
                    $"备份格式版本：{manifest.FormatVersion}\n" +
                    $"应用版本：{(string.IsNullOrWhiteSpace(manifest.AppVersion) ? "未知" : manifest.AppVersion)}\n" +
                    $"备份时间：{manifest.CreatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}\n" +
                    $"包含文件：{manifest.Files.Count} 个\n\n" +
                    "导入后将在下次启动 Shortpad 时生效；替换失败会自动恢复当前数据。\n是否继续？",
                    "导入配置", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (answer != MessageBoxResult.Yes)
                {
                    ConfigArchiveService.DiscardPendingImport(pending);
                    pending = null;
                    return;
                }

                ConfigArchiveService.PersistPendingImport(pending);
                pending = null;
                new ToastManager().Show("导入准备完成，重启 Shortpad 后生效", ToastType.Success);
                MessageBox.Show(
                    "导入准备完成。\n请关闭并重新打开 Shortpad，配置将在启动时校验并应用。",
                    "导入配置", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                if (pending != null) ConfigArchiveService.DiscardPendingImport(pending);
                AppLog.Error("导入配置失败", ex);
                new ToastManager().Show("导入配置失败！", ToastType.Error);
                MessageBox.Show($"导入配置失败：\n{ex.Message}", "导入配置", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetConfigButtonsEnabled(true);
            }
        }

        private void SetConfigButtonsEnabled(bool enabled)
        {
            BackupDataButton.IsEnabled = enabled;
            ExportConfigButton.IsEnabled = enabled;
            ImportConfigButton.IsEnabled = enabled;
        }

        /// <summary>
        /// 复制文件夹内容到目标路径
        /// </summary>
        /// <param name="sourceFolder"> 源文件夹路径 </param>
        /// <param name="targetFolder"> 目标文件夹路径 </param>
        private void CopyFolder(string sourceFolder, string targetFolder)
        {
            Directory.CreateDirectory(targetFolder);
            if ((File.GetAttributes(targetFolder) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("不支持复制到链接目录。");
            foreach (string file in Directory.GetFiles(sourceFolder))
            {
                if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("不支持复制链接文件。");
                string name = Path.GetFileName(file);
                if ((name.EndsWith(".db-wal", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith(".db-shm", StringComparison.OrdinalIgnoreCase) ||
                     name.EndsWith(".db-journal", StringComparison.OrdinalIgnoreCase)) &&
                    File.Exists(file[..file.LastIndexOf('-')])) continue;
                string destination = Path.Combine(targetFolder, name);
                if (File.Exists(destination) && (File.GetAttributes(destination) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("不支持覆盖链接文件。");
                if (name.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(destination + "-wal") || File.Exists(destination + "-shm") || File.Exists(destination + "-journal"))
                        throw new IOException("目标数据库正在使用，请选择其他目录。");
                    string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        Database.Upgrade.DatabaseSnapshot.CreateConsistentCopy(file, temporary);
                        File.Move(temporary, destination, true);
                    }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                }
                else File.Copy(file, destination, true);
            }
            foreach (string folder in Directory.GetDirectories(sourceFolder))
            {
                if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("不支持复制链接目录。");
                CopyFolder(folder, Path.Combine(targetFolder, Path.GetFileName(folder)));
            }
        }

        private static void EnsureSeparateFolders(string source, string target)
        {
            if (IsSamePath(source, target) || IsSubdirectory(source, target) || IsSubdirectory(target, source))
                throw new IOException("源目录和目标目录不能相同或互相包含。");
        }

        // 获取临时数据大小
        private async void GetTempDataSize()
        {
            TempSize.Text = await GetTempDataSizeAsync();
        }

        // 获取临时数据大小（异步）
        public async Task<string> GetTempDataSizeAsync()
        {
            string tempDataPath = AppPathHelper.TempDataFolder;
            if (Directory.Exists(tempDataPath)) // 检查文件夹是否存在
            {
                try
                {
                    long folderSize = 0;
                    string folderSizeString = "B"; // 默认单位为字节
                    DirectoryInfo directoryInfo = new DirectoryInfo(tempDataPath); // 创建 DirectoryInfo 对象
                    var files = directoryInfo.EnumerateFiles("*", SearchOption.AllDirectories); // 获取所有文件（包括子文件夹）                 
                    foreach (var file in files) // 遍历所有文件并累加大小
                    {
                        folderSize += file.Length;
                    }

                    // 转换数据大小和单位
                    folderSize = DataSizeHelper.ConversionData((int)folderSize); // 转换数据大小
                    folderSizeString = DataSizeHelper.ConversionUnits((int)folderSize); // 转换单位

                    if (folderSize > 0)
                        CleanTempDataButton.IsEnabled = true; // 启用清理按钮
                    return $"{folderSize} {folderSizeString}"; // 返回数据大小和单位
                }
                catch{}
            }
            return "0 B"; // 返回0字节
        }

        // 清理临时数据
        private void CleanTempDataButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string tempDataPath = AppPathHelper.TempDataFolder;
                if (Directory.Exists(tempDataPath))
                {
                    Directory.Delete(tempDataPath, true); // 递归删除整个文件夹
                }
                Directory.CreateDirectory(tempDataPath); // 重新创建空文件夹
                var toastSuccess = new ToastManager();
                toastSuccess.Show("清理完成！", ToastType.Success);
            }
            catch (Exception ex)
            {
                var toastError = new ToastManager();
                toastError.Show("清理失败：" + ex.Message, ToastType.Error);
            }
        }

        private void AboutShortpadGrid_Loaded(object sender, RoutedEventArgs e)
        {
            AutomaticUpdate.IsChecked = UpdateService.Current.Automatic;
            UpdateStatus.Text = UpdateService.Current.Result?.Message ?? "尚未检查更新";
            UpdateService.Current.PropertyChanged += UpdateStatusChanged;
            _usageLoadedAt = DateTime.Now;
            var convention = SettingDatabase.GetAllConventions().FirstOrDefault();
            _usageAtLoad = (convention?.TotalUsageTime ?? 0) +
                (_usageLoadedAt - AppStateManager.RecordedTime).TotalSeconds;
            RefreshUsageTime();
            _usageTimer.Start();
        }

        private void RefreshUsageTime()
        {
            var now = DateTime.Now;
            static string FormatDuration(double seconds)
            {
                var duration = TimeSpan.FromSeconds(Math.Max(0, seconds));
                return $"{(long)duration.TotalHours}:{duration:mm}:{duration:ss}";
            }

            TotalUsageTimeTextBlock.Text = FormatDuration(_usageAtLoad + (now - _usageLoadedAt).TotalSeconds);
            CurrentUsingTimeTextBlock.Text = FormatDuration((now - AppStateManager.StartTime).TotalSeconds);
        }

        private void AboutShortpadGrid_Unloaded(object sender, RoutedEventArgs e)
        {
            UpdateService.Current.PropertyChanged -= UpdateStatusChanged;
            _usageTimer.Stop();
        }

        // 点击按钮修改配置文件，更改数据文件夹路径
        private void ChangeDataFolderButton_Click(object sender, RoutedEventArgs e)
        {
            using var folderDialog = new System.Windows.Forms.FolderBrowserDialog() { Description = "选择新的数据根目录", UseDescriptionForTitle = true };
            if (folderDialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                string selectedPath = folderDialog.SelectedPath;
                string oldRoot = AppPathHelper.AppDataRoot; // 切换前旧根目录
                var toast = new ToastManager();
                if (!HandleMigrationIfNeeded(oldRoot, Path.GetFullPath(selectedPath), toast)) return;
                if (AppPathHelper.TrySetAppDataRoot(selectedPath, out var resolved))
                {
                    string newRoot = resolved ?? AppPathHelper.AppDataRoot;

                    // 迁移数据库中路径引用
                    try
                    {
                        var buttonDb = new ButtonDatabase();
                        buttonDb.MigrateImagePathRoot(oldRoot, newRoot);
                        AppearanceRepository.MigrateAppearanceBackgroundImagePathRoot(oldRoot, newRoot);
                    }
                    catch { }

                    RefreshPathsAndEnsureDirectories(); // 刷新路径展示并确保目录存在，同时更新临时大小
                    toast.Show($"设置成功！", ToastType.Success);
                }
                else
                {
                    toast.Show("设置失败，请选择有效路径或检查权限。", ToastType.Error);
                }
            }
        }

        /// <summary>
        /// 刷新路径展示并确保目录存在，同时更新临时大小
        /// </summary>
        private void RefreshPathsAndEnsureDirectories()
        {
            AppPathHelper.EnsureAllDirectoriesExist(); // 确保所有目录存在
            RootFolderPath.Text = AppPathHelper.AppDataRoot; // 设置根文件夹路径
            DatabaseFolderPath.Text = AppPathHelper.DatabaseFolder; // 设置数据库文件夹路径
            LocalIconsFolderPath.Text = AppPathHelper.LocalIconsFolder; // 设置图标文件夹路径
            GetTempDataSize(); // 获取临时数据大小
        }

        /// <summary>
        /// 根据用户选择执行数据迁移与可选删除旧目录。
        /// </summary>
        /// <param name="oldRoot">旧根目录</param>
        /// <param name="newRoot">新根目录</param>
        /// <param name="toast">ToastManager 实例</param>
        private bool HandleMigrationIfNeeded(string oldRoot, string newRoot, ToastManager toast)
        {
            if (IsSamePath(oldRoot, newRoot))
            {
                return true;
            }

            try { EnsureSeparateFolders(oldRoot, newRoot); }
            catch (IOException ex)
            {
                toast.Show(ex.Message, ToastType.Warning);
                return false;
            }

            var migrate = MessageBox.Show(
                $"是否将现有数据从:\n{oldRoot}\n迁移(覆盖)到:\n{newRoot}?",
                "迁移数据",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (migrate == MessageBoxResult.Yes)
            {
                try
                {
                    CopyFolder(oldRoot, newRoot);
                    toast.Show("数据已复制，旧目录已保留。", ToastType.Common);
                }
                catch (Exception ex)
                {
                    toast.Show("迁移失败：" + ex.Message, ToastType.Error);
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// 判断路径是否相同（忽略大小写，规范化）
        /// </summary>
        /// <param name="pathA">路径A</param>
        /// <param name="pathB">路径B</param>
        /// <returns>是否相同</returns>
        private static bool IsSamePath(string pathA, string pathB)
        {
            try
            {
                var a = Path.GetFullPath(pathA).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); // 规范化路径A
                var b = Path.GetFullPath(pathB).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); // 规范化路径B
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); // 判断是否相同
            }
            catch { return false; }
        }

        /// <summary>
        /// 判断 child 是否位于 parent 子目录中
        /// </summary>
        /// <param name="parent">父目录路径</param>
        /// <param name="child">子目录路径</param>
        /// <returns>是否为子目录</returns>
        private static bool IsSubdirectory(string parent, string child)
        {
            try
            {
                var parentFull = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar; // 规范化父目录路径
                var childFull = Path.GetFullPath(child).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar; // 规范化子目录路径
                return childFull.StartsWith(parentFull, StringComparison.OrdinalIgnoreCase); // 判断是否为子目录
            }
            catch { return false; }
        }

        // 查看开源组件与协议
        private void ViewOpenSourceButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var resource = Application.GetResourceStream(
                    new Uri("/Shortpad;component/ComponentLicenses.txt", UriKind.Relative))
                    ?? throw new FileNotFoundException("找不到组件许可资源。");
                using var stream = resource.Stream;
                string tempPath = WriteLicenseFile(stream, Path.GetTempPath());
                var start = new ProcessStartInfo("notepad.exe") { UseShellExecute = false };
                start.ArgumentList.Add(tempPath);
                Process.Start(start);
            }
            catch (Exception ex)
            {
                AppLog.Error("打开组件许可信息失败", ex);
                new ToastManager().Show("无法打开组件许可信息。", ToastType.Error);
            }
        }

        internal static string WriteLicenseFile(Stream stream, string directory)
        {
            // WPF 资源 URI 不是文件系统路径。
            string path = Path.Combine(directory, $"Shortpad-ComponentLicenses-{Guid.NewGuid():N}.txt");
            using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            stream.CopyTo(output);
            return path;
        }
    }

    /// <summary>
    /// 版本信息根对象，对应VersionInfo.json的结构
    /// </summary>
    public class VersionInfoRoot
    {
        public string LatestVersion { get; set; }// 最新版本号
        public List<VersionItem> Versions { get; set; }// 所有版本的详细信息列表
    }
    /// <summary>
    /// 单个版本的信息
    /// </summary>
    public class VersionItem
    {
        public string Version { get; set; }// 版本号
        public string DownloadUrl { get; set; }// 下载地址
        public string DownloadUrlWithNet { get; set; }// 备用下载地址
        public string Changelog { get; set; }// 变更日志（多行字符串）
        public string ReleaseDate { get; set; }// 发布日期
        public bool IsLatest { get; set; }// 是否为最新版本
    }
}
