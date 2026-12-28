using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Shortpad.Helpers.Platform;
using Shortpad.Helpers.UI;
using Shortpad.Managers;
using Shortpad.UI.Media;

namespace Shortpad.Windows.MainWindows;

/// <summary>场景图标选择窗口：提供内置、系统与本地图标，并按网格分页加载。</summary>
public partial class SelectImageWindow : Window
{
    public static readonly DependencyProperty TileSizeProperty = DependencyProperty.Register(
        nameof(TileSize), typeof(double), typeof(SelectImageWindow), new PropertyMetadata(80d));
    public double TileSize
    {
        get => (double)GetValue(TileSizeProperty);
        private set => SetValue(TileSizeProperty, value);
    }

    private void TileGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged || e.NewSize.Width <= 0 || sender is not System.Windows.Controls.Primitives.UniformGrid grid) return;
        const double minimumCell = 86; // 80 DIP 图块加项目边距与边框
        int columns = Math.Max(1, (int)(e.NewSize.Width / minimumCell));
        grid.Columns = columns;
        // 每格约 86 DIP，扣除 6 DIP 间距后作为图块边长。
        TileSize = Math.Max(1, e.NewSize.Width / columns - 6);
    }

    public ObservableCollection<IconChoice> ImageItems { get; } = new();
    public string SelectedImagePath { get; private set; } = "";
    public event EventHandler<string>? ImageConfirmed;
    private List<IconChoice> local = [];
    private List<IconChoice> filtered = [];
    private bool ready;
    private int loaded;

    public SelectImageWindow()
    {
        InitializeComponent();
        AppThemeHelper.AttachWindow(this);
        ImageListView.ItemsSource = ImageItems;
    }

    private void SelectImageWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (ready) return;
        ready = true;
        RefreshChoices();
    }

    private static List<IconChoice> BuiltIns()
    {
        (string Name, string Path)[] entries =
        [
            ("文件", "Actions/action_open_file"), ("文件夹", "Actions/action_open_folder"),
            ("运行", "Actions/action_run"), ("网址", "Actions/action_open_web"),
            ("插件", "Actions/action_load_plugin"), ("命令", "Actions/action_execute_command"),
            ("文本片段", "Actions/action_text_snippet"), ("组合动作", "Actions/action_sequence"),
            ("动作页", "Actions/action_open_page"), ("复制", "Actions/action_copy"),
            ("剪切", "Actions/action_cut"), ("编辑", "Actions/action_edit"),
            ("导入", "Actions/action_import"), ("粘贴", "Actions/paste_text"),
            ("全局", "Scenes/scene_global"), ("桌面", "Scenes/scene_desktop"),
            ("设置", "Windows/window_settings"), ("搜索", "Buttons/button_search")
        ];
        return entries.Select(entry =>
        {
            string path = "/Resources/Images/" + entry.Path + ".png";
            // 旧 PNG 路径统一经兼容映射解析为矢量图标；无法解析的条目直接隐藏。
            LegacyIconMap.TryResolve(path, out var image);
            return new IconChoice(entry.Name, path, image, true);
        }).Where(x => x.Preview != null).ToList();
    }

    private static List<IconChoice> SystemChoices()
    {
        (string Name, System.Drawing.Icon Icon)[] icons =
        [
            ("应用程序", System.Drawing.SystemIcons.Application), ("信息", System.Drawing.SystemIcons.Information),
            ("警告", System.Drawing.SystemIcons.Warning), ("错误", System.Drawing.SystemIcons.Error),
            ("问题", System.Drawing.SystemIcons.Question), ("安全盾牌", System.Drawing.SystemIcons.Shield)
        ];
        return icons.Select(x =>
        {
            var image = Imaging.CreateBitmapSourceFromHIcon(x.Icon.Handle, Int32Rect.Empty,
                System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return new IconChoice(x.Name, "", image, false);
        }).ToList();
    }

    private void RefreshChoices()
    {
        if (!ready) return;
        var localVisibility = CategoryBox.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        SelectFileButton.Visibility = RefreshLocalButton.Visibility = localVisibility;
        IEnumerable<IconChoice> source;
        if (CategoryBox.SelectedIndex == 0) source = BuiltIns();
        else if (CategoryBox.SelectedIndex == 2) source = SystemChoices();
        else
        {
            if (local.Count == 0)
            {
                // 本地图标目录只在首次切换到该分类时扫描，刷新按钮会清空此缓存。
                string folder = AppPathHelper.LocalIconsFolder;
                if (Directory.Exists(folder))
                    local = Directory.EnumerateFiles(folder).Where(IsImageFile)
                        .Select(p => new IconChoice(Path.GetFileName(p), p, local: true)).ToList();
            }
            source = local;
        }
        string query = SearchBox.Text.Trim();
        filtered = source.Where(x => x.FileName.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        ImageItems.Clear();
        loaded = 0;
        SelectedImagePath = "";
        ConfirmButton.IsEnabled = false;
        AppendBatch();
    }

    private static bool IsImageFile(string path) => Path.GetExtension(path).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".ico" or ".svg";
    private void AppendBatch()
    {
        // 每次追加 60 个图块，避免一次创建过多可视化元素拖慢打开速度。
        foreach (var item in filtered.Skip(loaded).Take(60)) ImageItems.Add(item);
        loaded = ImageItems.Count;
        LoadMoreButton.Visibility = loaded < filtered.Count ? Visibility.Visible : Visibility.Collapsed;
    }
    private void CategoryChanged(object sender, SelectionChangedEventArgs e) => RefreshChoices();
    private void SearchChanged(object sender, TextChangedEventArgs e) => RefreshChoices();
    private void LoadImages(object sender, RoutedEventArgs e) => AppendBatch();
    private void RefreshLocal(object sender, RoutedEventArgs e) { local.Clear(); RefreshChoices(); }
    private void ManageLocal(object sender, RoutedEventArgs e)
    {
        AppPathHelper.EnsureDirectoryExists(AppPathHelper.LocalIconsFolder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppPathHelper.LocalIconsFolder)
        { UseShellExecute = true });
    }
    private void SelectImage(object sender, SelectionChangedEventArgs e) => ConfirmButton.IsEnabled = ImageListView.SelectedItem is IconChoice;
    private void ConfirmImage(object sender, System.Windows.Input.MouseButtonEventArgs e) => AddIcon(sender, e);
    private void AddIcon(object sender, RoutedEventArgs e)
    {
        if (ImageListView.SelectedItem is not IconChoice item) return;
        string path = item.Path;
        if (string.IsNullOrEmpty(path))
        {
            if (item.Preview is null) return;
            AppPathHelper.EnsureDirectoryExists(AppPathHelper.LocalIconsFolder);
            path = new IconManager().SaveIconToFile(item.Preview);
            if (string.IsNullOrEmpty(path)) return;
        }
        Complete(path);
    }
    private void Complete(string path)
    {
        SelectedImagePath = path;
        ImageConfirmed?.Invoke(this, path);
        Close();
    }
    private void SelectLocalIcons(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "支持的图标|*.png;*.ico;*.svg;*.exe;*.jpg;*.jpeg;*.bmp;*.gif|所有文件|*.*",
            Title = "选择图片文件"
        };
        if (dialog.ShowDialog(this) != true) return;
        string path = dialog.FileName;
        if (Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            if (ApplicationIconExtractor.Extract(path) is not { } image) return;
            AppPathHelper.EnsureDirectoryExists(AppPathHelper.LocalIconsFolder);
            path = new IconManager().SaveIconToFile(image);
            if (string.IsNullOrEmpty(path)) return;
        }
        else if (!IsImageFile(path)) return;
        Complete(path);
    }
    private void CancelSelect(object sender, RoutedEventArgs e) => Close();
    private void SelectImageWindow_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { Close(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.S && !SearchBox.IsKeyboardFocusWithin && ConfirmButton.IsEnabled)
        { AddIcon(sender, e); e.Handled = true; }
    }
}

public sealed class IconChoice : INotifyPropertyChanged
{
    private static readonly SemaphoreSlim Workers = new(4);
    private ImageSource? preview;
    private int started;
    public string FileName { get; }
    public string Path { get; }
    public bool IsVector { get; }
    public bool IsLocal { get; }
    public bool IsSystem => !IsLocal && !IsVector;
    public event PropertyChangedEventHandler? PropertyChanged;
    public IconChoice(string name, string path, ImageSource? image = null, bool vector = false, bool local = false)
    { FileName = name; Path = path; preview = image; IsVector = vector; IsLocal = local; }
    public ImageSource? Preview
    {
        get
        {
            // 首次访问时按需异步加载；Interlocked 保证每个条目只启动一次加载。
            if (preview == null && !string.IsNullOrEmpty(Path) && !IsVector && Interlocked.Exchange(ref started, 1) == 0)
                _ = LoadAsync();
            return preview;
        }
    }
    private async Task LoadAsync()
    {
        await Workers.WaitAsync();
        try
        {
            var image = await Task.Run(() =>
            {
                try
                {
                    ImageSource? result = System.IO.Path.GetExtension(Path).Equals(".svg", StringComparison.OrdinalIgnoreCase)
                        ? IconManager.LoadSvgToBitmapImage(Path) : IconThumbnailLoader.Load(Path);
                    // 冻结后的图像可安全跨线程返回并在 WPF 控件中共享。
                    if (result?.CanFreeze == true && !result.IsFrozen) result.Freeze();
                    return result;
                }
                catch (Exception) { return null; }
            });
            if (image != null && image.IsFrozen)
            {
                preview = image;
                PropertyChanged?.Invoke(this, new(nameof(Preview)));
            }
        }
        finally { Workers.Release(); }
    }
}
