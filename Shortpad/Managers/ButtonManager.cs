using System.Collections.Concurrent;
using Shortpad.Contracts.Plugins;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Shortpad.Windows.MainWindows;
using Shortpad.Helpers.Business;
using Shortpad.Contracts.Models;
using System.Windows.Controls;
using Shortpad.Helpers.Common;
using System.Threading.Tasks;
using Shortpad.Database.Core;
using Shortpad.Windows.Menus;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Data;
using Shortpad.Plugins;
using Shortpad.Helpers.UI;
using Shortpad.Windows;
using Shortpad.Models;
using WpfAnimatedGif;
using System.Windows;
using System.IO;
using Shortpad.UI.Converters;
using Shortpad.UI.UserControls;

namespace Shortpad.Managers
{
    public class ButtonManager
    {
        /// <summary>
        /// 管理窗口（ActionPageManageWindow）中按钮的固定渲染尺寸
        /// 与该窗口硬编码的画布高度（280 / 215）保持一致
        /// </summary>
        public const double ManageWindowButtonSize = 65;

        /// <summary>
        /// 管理窗口中按钮标题的最大宽度。
        /// </summary>
        public const double ManageWindowTitleMaxWidth = 60;

        private readonly HashSet<BaseMenuWindow> _openMainMenus = new();
        private bool _shuttingDown;
        public bool isClosing { get => _shuttingDown || _openMainMenus.Count != 0; set => _shuttingDown = value; }
        public bool isDragging, shouldHideTooltip;
        public const string ButtonDataFormat = "ButtonData";
        private readonly IconManager iconManager = new();
        private readonly ButtonDatabase db2 = new();
        private Point initialMousePosition;
        private string SourceTableName;
        private Button SourceButton;

        // 外观设置缓存
        private Shortpad.Models.Settings.Appearance? _appearance;
        private Shortpad.Models.Settings.Appearance? Appearance =>
            _appearance ??= SettingDatabase.GetAppearanceSettings().FirstOrDefault();

        public void InvalidateAppearance() => _appearance = null;

        // 图标内存缓存。
        // 键含解码宽度，用户调整按钮大小后同一图标会产生新键；
        // 若不设上限，切换几档尺寸就会把旧条目永久留在内存里。
        private static readonly ConcurrentDictionary<(string, int), ImageSource> _iconCache = new();

        /// <summary>当前图标缓存条目数，供诊断与测试使用</summary>
        internal static int IconCacheCount => _iconCache.Count;

        /// <summary>图标缓存最多保留的条目数，超出后按最早写入的顺序淘汰</summary>
        private const int IconCacheLimit = 512;
        private const long IconCacheByteLimit = 64L * 1024 * 1024;
        private static long _iconCacheBytes;

        private static readonly ConcurrentQueue<(string, int)> _iconCacheOrder = new();
        private static readonly object _iconCacheGate = new();

        private static void TrimIconCache()
        {
            // 只裁到上限为止，正常情况下命中缓存不会进入这里
            lock (_iconCacheGate)
            {
                while ((_iconCache.Count > IconCacheLimit || _iconCacheBytes > IconCacheByteLimit) && _iconCacheOrder.TryDequeue(out var oldest))
                    if (_iconCache.TryRemove(oldest, out var removed)) _iconCacheBytes -= EstimatedBytes(removed);
            }
        }

        private static long EstimatedBytes(ImageSource source) => source is BitmapSource bitmap
            ? (long)bitmap.PixelWidth * bitmap.PixelHeight * 4 : 0;

        public ButtonManager()
        {
            var Convention = SettingDatabase.GetAllConventions().FirstOrDefault();
            shouldHideTooltip = Convention.HideTooltip;
        }

        public void Button_PreviewDragOver(object sender, DragEventArgs e)
        {
            e.Handled = true;
            Button button = sender as Button;
            bool isCtrlPressed = App.GetCtrlKeyState();
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = button?.Tag == null ? DragDropEffects.Copy : DragDropEffects.None;
            }
            else if (e.Data.GetDataPresent(ButtonDataFormat))
            {
                e.Effects = DragDropEffects.Move;
            }
            else if (e.Data.GetDataPresent(typeof(ButtonData)))
            {
                e.Effects = isCtrlPressed ? DragDropEffects.Copy : DragDropEffects.Move;
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
        }

        /// <summary>
        /// 处理文件拖拽到按钮上
        /// </summary>
        public void Button_Drop(object sender, DragEventArgs e, double buttonSize, double titleMaxWidth, string tableName)
        {
            Button TargetButton = sender as Button;
            if (TargetButton == null || TargetButton == SourceButton) return;
            if (e.Data.GetDataPresent(typeof(ButtonData)))
                ProcessButtonDrop(TargetButton, SourceTableName, tableName, buttonSize, titleMaxWidth);
            else if (e.Data.GetDataPresent(DataFormats.FileDrop))
                ProcessFileDrop(e, TargetButton, buttonSize, titleMaxWidth, tableName);
            else if (e.Data.GetDataPresent(DataFormats.Text))
                ProcessTextDrop(e, TargetButton, tableName);
        }

        /// <summary>
        /// 处理文本拖拽
        /// </summary>
        private void ProcessTextDrop(DragEventArgs e, Button targetButton, string tableName)
        {
            string text = e.Data.GetData(DataFormats.Text) as string;
            if (string.IsNullOrEmpty(text)) return;
            if (Uri.TryCreate(text, UriKind.Absolute, out Uri url))
            {
                int buttonId = GetButtonId(targetButton);
                _ = ProcessUrlDrop(url.ToString(), buttonId, tableName);
            }
        }

        /// <summary>
        /// 处理按钮拖拽到其他按钮上
        /// </summary>
        private void ProcessButtonDrop(Button targetButton, string tableName1, string tableName2, double buttonSize, double titleMaxWidth)
        {
            if (SourceButton == null) return;
            int buttonID1 = GetButtonId(SourceButton);
            int buttonID2 = GetButtonId(targetButton);

            // Ctrl 拖拽 = 复制，普通拖拽 = 移动或交换
            bool copy = Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl);
            if (!db2.ExchangeButtonID(buttonID1, tableName1, buttonID2, tableName2, copy))
            {
                // 覆盖被拒绝或源格位为空：数据库未改动，界面也不应刷新
                if (copy)
                {
                    var toast = new ToastManager();
                    toast.Show("目标位置已有动作，不可再添加新动作。", ToastType.Error);
                }

                SourceButton = null;
                return;
            }

            var sourceData = SourceButton.Tag as ButtonData;
            var targetData = targetButton.Tag as ButtonData;

            if (copy)
                RefreshButtonDisplay(targetButton, sourceData, buttonSize, titleMaxWidth); // 源动作保留，只刷新目标
            else
            {
                RefreshButtonDisplay(SourceButton, targetData, buttonSize, titleMaxWidth);
                RefreshButtonDisplay(targetButton, sourceData, buttonSize, titleMaxWidth);
            }

            SourceButton = null;

            AppStateManager.NotifyActionPageChanged(tableName1);
            if (tableName1 != tableName2) AppStateManager.NotifyActionPageChanged(tableName2);
        }

        /// <summary>
        /// 处理文件拖拽
        /// </summary>
        private void ProcessFileDrop(DragEventArgs e, Button TargetButton, double buttonSize, double titleMaxWidth, string tableName)
        {
            string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
            if (files.Length <= 0) return;

            if (files.Length == 1)
                ProcessSingleFileDrop(TargetButton, files[0], buttonSize, titleMaxWidth, tableName);
            else
                ProcessMultipleFileDrop(TargetButton, files, buttonSize, titleMaxWidth, tableName);

            UpdateButtonDisplay(TargetButton, tableName, buttonSize, titleMaxWidth);
        }

        /// <summary>
        /// 更新按钮显示
        /// </summary>
        private void UpdateButtonDisplay(Button button, string tableName, double buttonSize, double titleMaxWidth)
        {
            int buttonId = GetButtonId(button);
            var buttonData = db2.GetButtonDataByID(buttonId, tableName);
            RefreshButtonDisplay(button, buttonData, buttonSize, titleMaxWidth);
        }

        /// <summary>
        /// 处理单个文件拖拽
        /// </summary>
        private void ProcessSingleFileDrop(Button button, string filePath, double buttonSize, double titleMaxWidth, string tableName)
        {
            int buttonId = GetButtonId(button);

            if (IsImage(filePath))
            {
                ProcessImageDrop(filePath, buttonId, tableName);
                return;
            }
            else if (Path.GetExtension(filePath).ToLower() == ".url")
            {
                ProcessUrlShortcutDrop(filePath, buttonId, tableName);
                return;
            }

            ImageSource iconSource = IconManager.GetIcon(filePath);
            string iconPath = "";
            if (iconSource != null)
            {
                iconPath = iconManager.CheckCachedIcon(filePath);
                if (string.IsNullOrEmpty(iconPath))
                    iconPath = iconManager.SaveIconToFile(iconSource);
            }

            ButtonData buttonData = Shortpad.Services.Files.FileActionFactory.Create(filePath, buttonId, iconPath);
            ActionSaveHelper.SaveAction(buttonData, tableName, notify: false);
            RefreshButtonDisplay(button, buttonData, buttonSize, titleMaxWidth);
        }

        /// <summary>
        /// 判断是否为图片文件
        /// </summary>
        private bool IsImage(string filePath)
        {
            string extension = Path.GetExtension(filePath).ToLower();
            return extension == ".jpg" || extension == ".jpeg" || extension == ".png" || extension == ".gif";
        }

        /// <summary>
        /// 处理图片拖拽
        /// </summary>
        private void ProcessImageDrop(string filePath, int buttonID, string tableName)
        {
            BitmapImage bitmap = new BitmapImage(new Uri(filePath));
            string iconPath = "";
            if (bitmap != null)
            {
                iconPath = iconManager.CheckCachedIcon(filePath);
                if (string.IsNullOrEmpty(iconPath))
                    iconPath = iconManager.SaveIconToFile(bitmap);
            }

            string fileName = Path.GetFileNameWithoutExtension(filePath);
            ButtonData buttonData = new ButtonData
            {
                ButtonID = buttonID,
                Title = fileName,
                Location = filePath,
                ImagePath = iconPath,
                Data1 = false.ToString(),
                Data2 = true.ToString(),
                Data3 = 0.ToString(),
                Description = $"打开图片: {fileName}",
                ActionType = ActionType.OpenFile,
            };
            ActionSaveHelper.SaveAction(buttonData, tableName, notify: false);
        }

        /// <summary>
        /// 处理 Internet 快捷方式文件拖拽
        /// </summary>
        private void ProcessUrlShortcutDrop(string filePath, int buttonID, string tableName)
        {
            string url = File.ReadAllText(filePath);
            string[] lines = File.ReadAllLines(filePath);
            foreach (string line in lines)
            {
                if (line.StartsWith("URL="))
                {
                    url = line.Substring("URL=".Length).Trim();
                    break;
                }
            }
            _ = ProcessUrlDrop(url, buttonID, tableName);
        }

        /// <summary>
        /// 处理多个文件拖拽
        /// </summary>
        private void ProcessMultipleFileDrop(Button button, string[] filePaths, double buttonSize, double titleMaxWidth, string tableName)
        {
            string filePath = FileTargets.Encode(filePaths.Select(p => new FileTarget(p)).ToArray());
            ImageSource iconSource = IconManager.GetIcon(filePaths[0]);
            string iconPath = "";
            if (iconSource != null)
            {
                iconPath = iconManager.CheckCachedIcon(filePaths[0]);
                if (string.IsNullOrEmpty(iconPath))
                    iconPath = iconManager.SaveIconToFile(iconSource);
            }

            string fileName = Path.GetFileNameWithoutExtension(filePaths[0]);
            int buttonId = GetButtonId(button);
            ButtonData buttonData = new ButtonData
            {
                ButtonID = buttonId,
                Title = $"{fileName}等{filePaths.Length}个文件(夹)",
                Location = filePath,
                ImagePath = iconPath,
                Data1 = false.ToString(),
                Data2 = true.ToString(),
                Data3 = 0.ToString(),
                Description = $"打开以{fileName}为首的多个文件:",
                ActionType = ActionType.OpenFile,
            };
            ActionSaveHelper.SaveAction(buttonData, tableName, notify: false);
            RefreshButtonDisplay(button, buttonData, buttonSize, titleMaxWidth);
        }

        /// <summary>
        /// 处理 URL 拖拽
        /// </summary>
        private async Task ProcessUrlDrop(string url, int buttonID, string tableName)
        {
            ImageSource iconSource = await iconManager.GetWebsiteIconAsync(url);
            string iconPath = "";
            if (iconSource != null)
            {
                iconPath = iconManager.CheckCachedIcon(url);
                if (string.IsNullOrEmpty(iconPath))
                    iconPath = iconManager.SaveIconToFile(iconSource);
            }

            ButtonData buttonData = new ButtonData
            {
                ButtonID = buttonID,
                Title = DomainHelper.GetWebsiteNameFromUrl(url),
                Location = url,
                ImagePath = iconPath,
                Data3 = 0.ToString(),
                Description = $"打开网页: {url}",
                ActionType = ActionType.OpenWebsite,
            };
            ActionSaveHelper.SaveAction(buttonData, tableName, notify: true);
        }

        /// <summary>
        /// 根据按钮尺寸计算标题最大宽度（主窗口使用：按钮大小减去左右边框宽度）。
        /// </summary>
        public double GetTitleMaxWidthForButtonSize(double buttonSize)
        {
            double borderWidth = Appearance?.BorderWidth ?? 0;
            return buttonSize - borderWidth * 2;
        }

        /// <summary>
        /// 刷新按钮显示内容（主窗口用：标题最大宽度由 buttonSize 与外观设置自动推导）
        /// </summary>
        public void RefreshButtonDisplay(Button button, ButtonData buttonInformation, double buttonSize)
        {
            double titleMaxWidth = GetTitleMaxWidthForButtonSize(buttonSize);
            RefreshButtonDisplayCore(button, buttonInformation, buttonSize, titleMaxWidth);
        }

        /// <summary>
        /// 刷新按钮显示内容（管理窗口 / 内部透传用：显式指定标题最大宽度）
        /// </summary>
        public void RefreshButtonDisplay(Button button, ButtonData buttonInformation, double buttonSize, double titleMaxWidth)
        {
            RefreshButtonDisplayCore(button, buttonInformation, buttonSize, titleMaxWidth);
        }

        /// <summary>
        /// 刷新按钮显示内容的统一实现
        /// </summary>
        private void RefreshButtonDisplayCore(Button button, ButtonData buttonInformation, double buttonSize, double titleMaxWidth)
        {
            if (buttonInformation == null || buttonInformation.Location == null)
            {
                ResetButtonDisplay(button);
                return;
            }

            // 内容未变就不重建：ItemsControl 复用容器时 Loaded 会反复触发，
            // 每次都替换 Content 会让按钮持续闪烁，也拖慢翻页。
            // 只在同一份数据且已渲染过时才跳过，换页拿到新数据必须重建。
            if (ReferenceEquals(button.Tag, buttonInformation) && button.Content is Grid)
            {
                LoadActionTooltip(button, buttonInformation);
                return;
            }

            button.Tag = buttonInformation;
            var grid = CreateButtonGrid(buttonInformation, buttonSize, titleMaxWidth);
            button.Content = grid;
            foreach (var tb in grid.Children.OfType<TextBlock>())
                tb.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { Source = button });
            LoadActionTooltip(button, buttonInformation);
        }

        /// <summary>
        /// 重置按钮显示
        /// </summary>
        private void ResetButtonDisplay(Button button)
        {
            button.Content = null;
            button.ToolTip = null;
            button.Tag = null;
        }

        /// <summary>
        /// 创建按钮网格
        /// </summary>
        private Grid CreateButtonGrid(ButtonData buttonInformation, double buttonSize, double titleMaxWidth)
        {
            Grid grid = new();
            if (!string.IsNullOrEmpty(buttonInformation.ImagePath))
            {
                AddImageToGrid(grid, buttonInformation, buttonSize);
            }

            if (!string.IsNullOrEmpty(buttonInformation.Title))
            {
                AddTitleToGrid(grid, buttonInformation, titleMaxWidth);
            }

            return grid;
        }

        /// <summary>
        /// 添加图像到网格，支持GIF动图
        /// </summary>
        private void AddImageToGrid(Grid grid, ButtonData buttonInformation, double buttonSize)
        {
            try
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                FrameworkElement image = LoadActionIcon(buttonInformation, buttonSize);

                string ext = Path.GetExtension(buttonInformation.ImagePath ?? "").ToLower();
                if (image is Image gifImage && ext == ".gif" && !string.IsNullOrEmpty(buttonInformation.ImagePath))
                {
                    var bitmap = new BitmapImage(new Uri(buttonInformation.ImagePath));
                    WpfAnimatedGif.ImageBehavior.SetAnimatedSource(gifImage, bitmap);
                }

                grid.Children.Add(image);
                Grid.SetRow(image, 0);
            }
            catch
            {
                var toast = new ToastManager();
                toast.Show($"图标加载失败：动作{buttonInformation.Title}的图标被移动或删除", ToastType.Error);
            }
        }

        /// <summary>
        /// 添加标题到网格
        /// </summary>
        private void AddTitleToGrid(Grid grid, ButtonData buttonInformation, double titleMaxWidth)
        {
            var appearance = Appearance;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock textBlock = LoadActionTitle(buttonInformation);
            textBlock.Visibility = appearance.HideActionNameAfterIcon ? Visibility.Collapsed : Visibility.Visible;
            if (appearance.AutoHideTitleBar)
            {
                ShrinkTextBlockFontToFit(textBlock, titleMaxWidth);
            }
            else
            {
                AutoEllipsisTextBlock(textBlock, (int)titleMaxWidth);
            }
            grid.Children.Add(textBlock);
            Grid.SetRow(textBlock, 1);
        }

        /// <summary>
        /// 加载动作图标
        /// </summary>
        private FrameworkElement LoadActionIcon(ButtonData buttonInformation, double buttonSize)
        {
            double imageSize = buttonSize / 2.0;
            var source = LoadIconSource(buttonInformation.ImagePath, imageSize);
            FrameworkElement image;
            if (IsLucideIconConverter.IsBuiltIn(source) ||
                string.Equals(System.IO.Path.GetExtension(buttonInformation.ImagePath), ".svg", StringComparison.OrdinalIgnoreCase)
                && IsMonochromeIcon(source))
            {
                var themed = new IconImage { Source = source, Width = imageSize, Height = imageSize,
                    HorizontalAlignment = HorizontalAlignment.Center };
                themed.SetResourceReference(IconImage.ColorProperty, "ImageBrush");
                image = themed;
            }
            else image = new Image { Width = imageSize, Height = imageSize, Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Source = source };

            if (Appearance.ShowActionIconShadow == true)
            {
                image.Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 8,
                    ShadowDepth = 2,
                    Opacity = 0.5
                };
            }

            return image;
        }

        // Preserve the colors of multicolor SVGs and extracted application icons.
        private static bool IsMonochromeIcon(ImageSource source)
        {
            if (source is not BitmapSource bitmap || bitmap.PixelWidth > 1024 || bitmap.PixelHeight > 1024)
                return false;
            var pixels = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
            int stride = pixels.PixelWidth * 4;
            byte[] data = new byte[stride * pixels.PixelHeight];
            pixels.CopyPixels(data, stride, 0);
            for (int i = 0; i < data.Length; i += 4)
                if (data[i + 3] > 16 && (Math.Abs(data[i] - data[i + 1]) > 12 ||
                    Math.Abs(data[i + 1] - data[i + 2]) > 12)) return false;
            return true;
        }

        /// <summary>
        /// 以显示尺寸的 2 倍解码图标，并加入内存缓存
        /// </summary>
        internal static ImageSource LoadIconSource(string path, double displaySize)
        {
            if (Shortpad.UI.Media.LegacyIconMap.TryResolve(path, out var legacyIcon))
                return legacyIcon!;

            int px = Math.Max(16, (int)(displaySize * 2));
            var key = (path, px);

            if (_iconCache.TryGetValue(key, out var cached)) return cached;

            BitmapImage bmp;
            if (string.Equals(Path.GetExtension(path), ".svg", StringComparison.OrdinalIgnoreCase))
                bmp = IconManager.LoadSvgToBitmapImage(path);
            else
            {
                bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = px;
                bmp.UriSource = new Uri(path);
                bmp.EndInit();
            }
            bmp.Freeze(); // 冻结后支持跨线程使用

            // 并发下可能已有同键条目，保留先到的那个即可
            lock (_iconCacheGate)
            {
                if (_iconCache.TryGetValue(key, out cached)) return cached;
                long bytes = EstimatedBytes(bmp);
                if (bytes <= IconCacheByteLimit)
                {
                    _iconCache[key] = bmp;
                    _iconCacheBytes += bytes;
                    _iconCacheOrder.Enqueue(key);
                    TrimIconCache();
                }
            }
            return bmp;
        }

        // 后台预加载图标
        public static Task PrewarmAsync(string commonStyle, double buttonSize) => Task.Run(() =>
        {
            try
            {
                var db = new ButtonDatabase();
                var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var style in new[] { "_global", commonStyle }.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var pageData = db.GetButtonDataByPage(style, 0);
                    if (pageData == null) continue;
                    foreach (var data in pageData.Values)
                    {
                        if (!string.IsNullOrEmpty(data?.ImagePath))
                            paths.Add(data.ImagePath);
                    }
                }

                if (paths.Count == 0) return;

                // 图标解码互相独立，并发预热可减小首次呼出前的等待
                Parallel.ForEach(paths,
                    new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Math.Max(1, Environment.ProcessorCount)) },
                    path => { try { LoadIconSource(path, buttonSize / 2.0); } catch { } });
            }
            catch { }
        });

        /// <summary>
        /// 重新读取行为相关设置（当前只有 HideTooltip），供常驻窗口在显示时刷新
        /// </summary>
        public void ReloadConventions()
        {
            var convention = SettingDatabase.GetAllConventions().FirstOrDefault();
            if (convention != null)
            {
                shouldHideTooltip = convention.HideTooltip;
            }
        }

        /// <summary>
        /// 加载动作名称
        /// </summary>
        private TextBlock LoadActionTitle(ButtonData buttonInformation)
        {
            var appearance = Appearance;
            var textBlock = new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                TextAlignment = TextAlignment.Center,
                Text = buttonInformation.Title
            };
            textBlock.FontSize = appearance.FontSize;
            return textBlock;
        }

        /// <summary>
        /// 加载动作提示
        /// </summary>
        private void LoadActionTooltip(Button button, ButtonData buttonInformation)
        {
            if (!shouldHideTooltip)
            {
                string toolTipText = null;
                if (!string.IsNullOrWhiteSpace(buttonInformation.Title) || !string.IsNullOrWhiteSpace(buttonInformation.Description))
                {
                    string name = !string.IsNullOrWhiteSpace(buttonInformation.Title) ? buttonInformation.Title : null;
                    string usage = !string.IsNullOrWhiteSpace(buttonInformation.Description) ? buttonInformation.Description : null;
                    toolTipText = (name + "\n" + usage).Trim('\n');
                }
                button.ToolTip = string.IsNullOrEmpty(toolTipText) ? null : toolTipText;
            }
        }

        /// <summary>
        /// 加载动作使用次数
        /// </summary>
        public void LoadActionUsedTimes(Button button, ButtonData data)
        {
            button.Content = null;
            TextBlock textBlock = new()
            {
                FontSize = 11,
                TextAlignment = TextAlignment.Center,
                Text = "使用次数" + "\n" + data.UsedTimes.ToString()
            };
            button.Content = textBlock;
        }

        // 鼠标左键按下时记录初始位置
        public void Button_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Button button = sender as Button;
            initialMousePosition = e.GetPosition(button);
            SourceButton = button;
            isDragging = false;
        }

        /// <summary>
        /// 鼠标移动时检查是否满足拖拽条件
        /// </summary>
        public void Button_PreviewMouseMove(object sender, MouseEventArgs e, bool isMainButton, string sourceTableName = null)
        {
            SourceTableName = sourceTableName;
            if (sender is Button button && e.LeftButton == MouseButtonState.Pressed)
            {
                Point currentPosition = e.GetPosition(button);
                double deltaX = currentPosition.X - initialMousePosition.X;
                double deltaY = currentPosition.Y - initialMousePosition.Y;
                double distance = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
                if (distance > 10 && !isDragging)
                {
                    isDragging = true;
                    if (isMainButton)
                    {
                        if (button.Tag is ButtonData data)
                            DragDrop.DoDragDrop(button, data, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.None);
                    }
                    else
                    {
                        string buttonName = button.Name;
                        DataObject data = new();
                        data.SetData(ButtonDataFormat, buttonName);
                        DragDrop.DoDragDrop(button, data, DragDropEffects.Move);
                    }
                }
            }
        }

        // 鼠标左键释放时重置状态
        public void Button_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e) => isDragging = false;

        /// <summary>
        /// 动态调整TextBlock的字体大小以适应最大宽度
        /// </summary>
        public void AutoEllipsisTextBlock(TextBlock textBlock, int maxWidth)
        {
            if (textBlock == null || string.IsNullOrEmpty(textBlock.Text)) return;
            if (maxWidth <= 0) return;

            textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (textBlock.DesiredSize.Width <= maxWidth) return;

            const string ellipsis = "...";
            string originalText = textBlock.Text;

            for (int length = originalText.Length - 1; length >= 0; length--)
            {
                textBlock.Text = originalText.Substring(0, length) + ellipsis;
                textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (textBlock.DesiredSize.Width <= maxWidth) return;
            }

            textBlock.Text = ellipsis;
        }

        /// <summary>
        /// 缩小TextBlock字号直到文本宽度小于等于按钮大小 - 按钮边框 * 2
        /// </summary>
        public void ShrinkTextBlockFontToFit(TextBlock textBlock, double maxWidth)
        {
            if (textBlock == null || string.IsNullOrEmpty(textBlock.Text)) return;
            if (maxWidth <= 0) return;

            var appearance = Appearance;
            double fontSize = appearance?.FontSize ?? 12;
            const double minFontSize = 1;

            textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            while (textBlock.DesiredSize.Width >= maxWidth && fontSize > minFontSize)
            {
                fontSize -= 0.1;
                textBlock.FontSize = fontSize;
                textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            }
        }

        /// <summary>
        /// 取按钮对应的格位 ID。
        /// 动作格位已改为模板生成（见 MainWindow 的 ActionSlotTemplate），控件不再有 Name，
        /// 因此优先读格位数据，再退回旧的控件名解析以兼容设置窗口等处手动创建的按钮。
        /// </summary>
        public static bool TryGetButtonId(Button? button, out int buttonId)
        {
            buttonId = -1;

            if (button?.DataContext is ActionSlotViewModel slot)
            {
                buttonId = slot.ButtonId;
                return true;
            }

            return ControlNameHelper.TryParseButtonId(button?.Name, out buttonId);
        }

        /// <summary>
        /// 取按钮对应的格位 ID，取不到时抛异常
        /// </summary>
        private static int GetButtonId(Button button) =>
            TryGetButtonId(button, out int buttonId)
                ? buttonId
                : throw new InvalidOperationException($"无法确定按钮的格位 ID: '{button?.Name}'");

        /// <summary>
        /// 打开指定菜单（统一管理所有菜单的打开）
        /// </summary>
        public void OpenMenu(object sender, string targetMenu, Window sourceWindow, string tableName)
        {
            if (sender is not Button button) return;

            bool isMainWindow = sourceWindow is MainWindow || sourceWindow is SearchWindow;

            Window menuWindow;
            try
            {
                menuWindow = CreateMenuInstance(targetMenu, button, tableName, sourceWindow);
            }
            catch (Exception ex)
            {
                // 菜单创建失败时窗口不应异常退出，但也不能完全静默，
                // 否则按钮右键没反应时无从定位（曾因取不到格位 ID 静默失败）。
                System.Diagnostics.Debug.WriteLine($"[OpenMenu] 创建菜单 {targetMenu} 失败: {ex}");
                return;
            }

            if (menuWindow is not BaseMenuWindow menu) return;

            if (isMainWindow)
            {
                BindMainWindowClosingFlag(menu);
            }

            menu.Show();
        }

        /// <summary>
        /// 菜单无论是失焦关闭还是按钮直接 Close，都要恢复主窗口的失焦关闭能力。
        /// </summary>
        private void BindMainWindowClosingFlag(BaseMenuWindow menu)
        {
            _openMainMenus.Add(menu);
            void ResetClosingFlag()
            {
                _openMainMenus.Remove(menu);
            }

            menu.ClosingOrHiding += ResetClosingFlag;
            menu.Closed += (_, _) => ResetClosingFlag();
        }

        /// <summary>
        /// 加载插件模块实例
        /// </summary>
        private IPluginModule LoadPluginModule(Button button)
        {
            try
            {
                if (button.Tag is not ButtonData buttonData || buttonData.ActionType != ActionType.LoadPlugin)
                    return null;

                if (string.IsNullOrEmpty(buttonData.Location) || !File.Exists(buttonData.Location))
                    return null;

                var assembly = System.Reflection.Assembly.LoadFrom(buttonData.Location);

                var moduleType = assembly.GetTypes()
                    .FirstOrDefault(t => typeof(IPluginModule).IsAssignableFrom(t) && !t.IsInterface && !t.IsAbstract);

                if (moduleType == null)
                    return null;

                return (IPluginModule)Activator.CreateInstance(moduleType);
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 检查扩展是否支持右键菜单
        /// </summary>
        public bool CheckPluginHasContextMenu(Button button) => LoadPluginModule(button)?.HasContextMenu ?? false;

        /// <summary>
        /// 尝试加载插件的右键菜单
        /// </summary>
        public void TryLoadPluginContextMenu(Button button, string tableName, Window sourceWindow)
        {
            try
            {
                if (button.Tag is not ButtonData buttonData || buttonData.ActionType != ActionType.LoadPlugin)
                    return;

                if (string.IsNullOrEmpty(buttonData.Location) || !File.Exists(buttonData.Location))
                    return;

                var assembly = System.Reflection.Assembly.LoadFrom(buttonData.Location);

                var menuType = assembly.GetTypes()
                    .FirstOrDefault(t => typeof(BaseMenuWindow).IsAssignableFrom(t) && !t.IsAbstract);

                if (menuType == null) return;

                int buttonId = GetButtonId(button);
                var menuInstance = (Window)Activator.CreateInstance(menuType,
                    buttonId, tableName, sourceWindow);

                if (menuInstance is not BaseMenuWindow menu) return;

                bool isMainWindow = sourceWindow is MainWindow || sourceWindow is SearchWindow;
                if (isMainWindow)
                {
                    BindMainWindowClosingFlag(menu);
                }

                SetMenuPositionAndShow(menuInstance, sourceWindow);
            }
            catch { }
        }

        /// <summary>
        /// 设置菜单位置并显示
        /// </summary>
        private void SetMenuPositionAndShow(Window menuWindow, Window sourceWindow)
        {
            var mousePos = System.Windows.Forms.Cursor.Position;
            menuWindow.Left = mousePos.X;
            menuWindow.Top = mousePos.Y;
            menuWindow.Show();
        }

        /// <summary>
        /// 创建菜单实例的工厂方法
        /// </summary>
        private Window CreateMenuInstance(string menuType, Button button, string tableName, Window sourceWindow)
        {
            return menuType switch
            {
                "OperationMenu" => new OperationMenu(GetButtonId(button), tableName, sourceWindow),
                "CreatActionMenu" => new CreateActionMenu(GetButtonId(button), tableName),
                "SelectActionPageMenu" => new SelectActionPageMenu(),
                "CustomMenu" => new CustomMenu(),
                "EditSceneMenu" => new EditSceneMenu(tableName),
                _ => throw new ArgumentException($"未知菜单类型: {menuType}")
            };
        }

        /// <summary>
        /// 处理地址文本内容（去掉首尾引号与空格）
        /// </summary>
        public static string ProcessLocation(string location)
        {
            if (string.IsNullOrEmpty(location)) return location ?? string.Empty;
            if (location.StartsWith("\"") && location.EndsWith("\""))
                return location.Substring(1, location.Length - 2).Trim();
            return location;
        }

        /// <summary>
        /// 通过拖拽删除动作
        /// </summary>
        public void DeleteActionByDrag(MainWindow mainWindow, string commonStyle)
        {
            if (SourceButton == null) return;
            string tableName = SourceTableName.StartsWith("_global") ? "_global" : commonStyle;
            int buttonID = GetButtonId(SourceButton);
            db2.DeleteAction(buttonID, tableName);
            mainWindow.UpdateButtonContent(buttonID, tableName);
        }

        /// <summary>
        /// 从剪贴板创建文件动作
        /// </summary>
        public bool CreateFileActionFromClipboard(int buttonID, string tableName)
        {
            if (!Clipboard.ContainsFileDropList()) return false;

            var fileList = Clipboard.GetFileDropList();
            if (fileList.Count <= 0) return false;

            string filePath = fileList[0];
            if (IsImage(filePath))
            {
                ProcessImageDrop(filePath, buttonID, tableName);
                return true;
            }
            else if (Path.GetExtension(filePath).ToLower() == ".url")
            {
                ProcessUrlShortcutDrop(filePath, buttonID, tableName);
                return true;
            }

            ImageSource iconSource = IconManager.GetIcon(filePath);
            string iconPath = "";
            if (iconSource != null)
            {
                iconPath = iconManager.CheckCachedIcon(filePath);
                if (string.IsNullOrEmpty(iconPath))
                    iconPath = iconManager.SaveIconToFile(iconSource);
            }

            string fileName = Path.GetFileNameWithoutExtension(filePath);
            ButtonData buttonData = new ButtonData
            {
                ButtonID = buttonID,
                Title = fileName,
                Location = filePath,
                ImagePath = iconPath,
                Data1 = false.ToString(),
                Data2 = true.ToString(),
                Data3 = 0.ToString(),
                Description = $"打开文件: {fileName}",
                ActionType = ActionType.OpenFile,
            };
            ActionSaveHelper.SaveAction(buttonData, tableName, notify: false);
            return true;
        }
    }
}
