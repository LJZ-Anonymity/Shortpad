using Shortpad.Database.SettingRepositories;
using Shortpad.Contracts.Models;
using Shortpad.Models.Settings;
using Shortpad.Database.Core;
using System.ComponentModel;
using System.Windows.Media;
using Shortpad.Managers;
using System.Windows;

namespace Shortpad.Windows.MainWindows
{
    /// <summary>
    /// 主窗口的视图模型，负责管理主界面的外观和行为属性，支持数据绑定和属性变更通知。
    /// </summary>
    internal class MainWindowViewModel : INotifyPropertyChanged
    {
        // 尺寸相关字段
        private double _buttonSize; // 按钮大小
        private double _buttonGap; // 按钮间隙
        private double _borderWidth; // 边框宽度
        private double _buttonCornerRadius; // 按钮圆角

        // 颜色相关字段
        private string _backgroundColor; // 背景颜色
        private string _borderColor; // 边框颜色
        private string _toolbarColor; // 工具栏颜色
        private string _toolbarIconColor; // 工具栏图标颜色

        // 圆点配色缓存：绑定每次求值都新建画刷会触发持续重绘，导致圆点闪烁
        private SolidColorBrush? _selectedBrush;
        private string? _selectedBrushSource;
        private SolidColorBrush? _unSelectedBrush;
        private string? _unSelectedBrushSource;
        private string _actionButtonColor; // 动作按钮颜色
        private string _actionButtonMouseOverColor; // 动作按钮鼠标悬停颜色
        private string _blankButtonColor; // 空白按钮颜色
        private string _blankButtonMouseOverColor; // 空白按钮鼠标悬停颜色
        private string _buttonTextColor; // 按钮文字颜色

        // 字体相关字段
        private double _fontSize; // 字体大小
        private FontWeight _fontWeight; // 修改类型

        // 背景图片相关字段
        private string _backgroundImagePath; // 背景图片路径
        private double _backgroundImageOpacity; // 背景图片不透明度

        // 模糊与圆角相关字段
        private int _blur; // 模糊模式
        private int _win11CornerRadius; // Win11圆角模式

        // 选项相关字段
        private bool _showActionButtonMouseOver; // 鼠标悬浮在动作按钮上时，放大显示按钮
        private bool _showAddImage; // 是否显示添加图片按钮

        private string _panelTitle = "Shortpad"; // 面板窗口标题，默认与新建库一致

        private bool _isPinned; // 是否固定窗口
        private bool _isLocked; // 是否锁定窗口

        /// <summary>
        /// 背景图片路径
        /// </summary>
        public string BackgroundImagePath
        {
            get => _backgroundImagePath;
            set { _backgroundImagePath = value; OnPropertyChanged(nameof(BackgroundImagePath)); }
        }

        /// <summary>
        /// 背景图片不透明度
        /// </summary>
        public double BackgroundImageOpacity
        {
            get => _backgroundImageOpacity;
            set { _backgroundImageOpacity = value; OnPropertyChanged(nameof(BackgroundImageOpacity)); }
        }

        /// <summary>
        /// Win11圆角模式
        /// </summary>
        public int Win11CornerRadius
        {
            get => _win11CornerRadius;
            set { _win11CornerRadius = value; OnPropertyChanged(nameof(Win11CornerRadius)); }
        }

        /// <summary>
        /// 外观设置中的背景色（如 #FFF3F3F3）
        /// </summary>
        public string BackgroundColor
        {
            get => _backgroundColor;
            set { _backgroundColor = value; OnPropertyChanged(nameof(BackgroundColor)); }
        }

        /// <summary>
        /// 按钮大小
        /// </summary>
        public double ButtonSize
        {
            get => _buttonSize;
            set { _buttonSize = value; OnPropertyChanged(nameof(ButtonSize)); }
        }

        /// <summary>
        /// 按钮间隙
        /// </summary>
        public double ButtonGap
        {
            get => _buttonGap;
            set { _buttonGap = value; OnPropertyChanged(nameof(ButtonGap)); }
        }

        /// <summary>
        /// 外观设置中的工具栏颜色
        /// </summary>
        public string ToolbarColor
        {
            get => _toolbarColor;
            set
            {
                _toolbarColor = value;
                OnPropertyChanged(nameof(ToolbarColor));
                OnPropertyChanged(nameof(UnSelectedBrush));
            }
        }

        /// <summary>
        /// 边框宽度
        /// </summary>
        public double BorderWidth
        {
            get => _borderWidth;
            set { _borderWidth = value; OnPropertyChanged(nameof(BorderWidth)); }
        }

        /// <summary>
        /// 按钮圆角
        /// </summary>
        public double ButtonCornerRadius
        {
            get => _buttonCornerRadius;
            set { _buttonCornerRadius = value; OnPropertyChanged(nameof(ButtonCornerRadius)); }
        }

        /// <summary>
        /// 边框颜色
        /// </summary>
        public string BorderColor
        {
            get => _borderColor;
            set { _borderColor = value; OnPropertyChanged(nameof(BorderColor)); }
        }

        /// <summary>
        /// 空白按钮颜色
        /// </summary>
        public string BlankButtonColor
        {
            get => _blankButtonColor;
            set { _blankButtonColor = value; OnPropertyChanged(nameof(BlankButtonColor)); }
        }

        /// <summary>
        /// 空白按钮鼠标悬停颜色
        /// </summary>
        public string BlankButtonMouseOverColor
        {
            get => _blankButtonMouseOverColor;
            set { _blankButtonMouseOverColor = value; OnPropertyChanged(nameof(BlankButtonMouseOverColor)); }
        }

        /// <summary>
        /// 字体大小
        /// </summary>
        public double FontSize
        {
            get => _fontSize;
            set { _fontSize = value; OnPropertyChanged(nameof(FontSize)); }
        }

        /// <summary>
        /// 字体粗细
        /// </summary>
        public FontWeight FontWeight
        {
            get => _fontWeight;
            set { _fontWeight = value; OnPropertyChanged(nameof(FontWeight)); }
        }

        /// <summary>
        /// 动作按钮颜色
        /// </summary>
        public string ActionButtonColor
        {
            get => _actionButtonColor;
            set { _actionButtonColor = value; OnPropertyChanged(nameof(ActionButtonColor)); }
        }

        /// <summary>
        /// 动作按钮鼠标悬停颜色
        /// </summary>
        public string ActionButtonMouseOverColor
        {
            get => _actionButtonMouseOverColor;
            set { _actionButtonMouseOverColor = value; OnPropertyChanged(nameof(ActionButtonMouseOverColor)); }
        }

        /// <summary>
        /// 鼠标悬浮在动作按钮上时，放大显示按钮
        /// </summary>
        public bool ShowActionButtonMouseOver
        {
            get => _showActionButtonMouseOver;
            set { _showActionButtonMouseOver = value; OnPropertyChanged(nameof(ShowActionButtonMouseOver)); }
        }

        /// <summary>
        /// 按钮文字颜色
        /// </summary>
        public string ButtonTextColor
        {
            get => _buttonTextColor;
            set { _buttonTextColor = value; OnPropertyChanged(nameof(ButtonTextColor)); }
        }

        /// <summary>
        /// 工具栏图标颜色
        /// </summary>
        public string ToolbarIconColor
        {
            get => _toolbarIconColor;
            set
            {
                _toolbarIconColor = value;
                OnPropertyChanged(nameof(ToolbarIconColor));
                OnPropertyChanged(nameof(SelectedBrush));
            }
        }

        /// <summary>
        /// 选中页面按钮颜色（动态绑定 ToolbarIconColor）。
        /// 结果按输入字符串缓存：绑定每次求值都新建画刷会让 Background 实例不断变化，
        /// 在 DataTrigger 下表现为圆点持续闪烁。
        /// </summary>
        public SolidColorBrush SelectedBrush
        {
            get
            {
                if (_selectedBrush is not null && _selectedBrushSource == ToolbarIconColor)
                    return _selectedBrush;

                _selectedBrushSource = ToolbarIconColor;
                _selectedBrush = CreateFrozenBrush(ParseColor(ToolbarIconColor));
                return _selectedBrush;
            }
        }

        /// <summary>
        /// 未选中页面按钮颜色（基于 ToolbarColor 计算暗色）。同样做了缓存。
        /// </summary>
        public SolidColorBrush UnSelectedBrush
        {
            get
            {
                if (_unSelectedBrush is not null && _unSelectedBrushSource == ToolbarColor)
                    return _unSelectedBrush;

                _unSelectedBrushSource = ToolbarColor;
                var color = ParseColor(ToolbarColor);
                _unSelectedBrush = CreateFrozenBrush(
                    Color.FromArgb(color.A, (byte)(color.R * 0.8), (byte)(color.G * 0.8), (byte)(color.B * 0.8)));
                return _unSelectedBrush;
            }
        }

        private static SolidColorBrush CreateFrozenBrush(Color color)
        {
            var brush = new SolidColorBrush(color);
            if (brush.CanFreeze)
                brush.Freeze();
            return brush;
        }

        /// <summary>
        /// 解析颜色字符串，无法解析或为空时退回透明色
        /// </summary>
        private static Color ParseColor(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return Colors.Transparent;
            try
            {
                return (Color)ColorConverter.ConvertFromString(value);
            }
            catch
            {
                return Colors.Transparent;
            }
        }

        /// <summary>
        /// 是否显示添加图片按钮
        /// </summary>
        public bool ShowAddImage
        {
            get => _showAddImage;
            set { _showAddImage = value; OnPropertyChanged(nameof(ShowAddImage)); }
        }

        /// <summary>
        /// 面板窗口标题：显示在标题栏，可在设置中修改
        /// </summary>
        public string PanelTitle
        {
            get => _panelTitle;
            set { _panelTitle = value; OnPropertyChanged(nameof(PanelTitle)); }
        }

        /// <summary>
        /// 是否固定窗口
        /// </summary>
        public bool IsPinned
        {
            get => _isPinned;
            set { _isPinned = value; OnPropertyChanged(nameof(IsPinned)); }
        }

        /// <summary>
        /// 是否锁定窗口
        /// </summary>
        public bool IsLocked
        {
            get => _isLocked;
            set { _isLocked = value; OnPropertyChanged(nameof(IsLocked)); }
        }

        /// <summary>
        /// 模糊模式
        /// </summary>
        public int Blur
        {
            get => _blur;
            set { _blur = value; OnPropertyChanged(nameof(Blur)); }
        }

        internal const string DefaultTable = "common";
        internal const string GlobalTable = "_global";
        private readonly IMainWindowDataSource _source;

        public ActionRegionViewModel Global { get; }
        public ActionRegionViewModel Common { get; }
        private bool _loopPageFlipping;

        public MainWindowViewModel(IMainWindowDataSource source, bool isDarkMode, bool isPinned, bool isLocked)
        {
            _source = source;
            Global = new ActionRegionViewModel(source, true, GlobalTable);
            Common = new ActionRegionViewModel(source, false, DefaultTable);
            ReloadAppearance(isDarkMode);
            ReloadConventions();
            IsPinned = isPinned;
            IsLocked = isLocked;
        }

        public string ResolveCommonTable(string? table) =>
            !string.IsNullOrWhiteSpace(table) && table != GlobalTable && _source.TableExists(table) ? table : DefaultTable;

        public void ReloadConventions()
        {
            var convention = _source.GetConventions();
            ShowAddImage = convention?.ShowAddImage ?? false;
            _loopPageFlipping = convention?.LoopPageFlipping ?? true;
            // 空值回退到默认标题，避免标题栏显示空白
            PanelTitle = string.IsNullOrWhiteSpace(convention?.PanelTitle) ? "Shortpad" : convention.PanelTitle;
        }

        public bool TrySwitchCommonScene(string? table)
        {
            if (IsLocked || string.Equals(Common.Table, table, StringComparison.Ordinal)) return false;
            var resolved = ResolveCommonTable(table);
            if (Common.Table == resolved) return false;
            Common.OpenScene(resolved);
            return true;
        }

        public bool MovePage(ActionRegionViewModel region, int direction) => region.MovePage(direction, _loopPageFlipping);

        public bool OpenActionPage(string table, int index)
        {
            if (table == GlobalTable)
                return Global.SelectPage(index, _loopPageFlipping);

            Common.OpenScene(ResolveCommonTable(table), index, _loopPageFlipping);
            return true;
        }

        /// <summary>
        /// 属性变更事件，支持数据绑定通知。
        /// </summary>
        public event PropertyChangedEventHandler PropertyChanged;
        /// <summary>
        /// 触发属性变更通知。
        /// </summary>
        /// <param name="name">属性名</param>
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public void ApplyAppearance(Appearance? appearance)
        {
            if (appearance == null) return;
            Shortpad.Helpers.Common.AppLog.Info($"[diag] ApplyAppearance theme={appearance.ThemeName} size={appearance.ButtonSize} gap={appearance.ButtonGap}");
            BackgroundImagePath = appearance.BackgroundImagePath;
            BackgroundImageOpacity = appearance.BackgroundImageOpacity;
            Win11CornerRadius = appearance.Win11CornerRadius;
            BackgroundColor = appearance.BackgroundColor;
            ButtonSize = appearance.ButtonSize;
            ButtonGap = appearance.ButtonGap;
            ToolbarColor = appearance.ToolbarColor;
            BorderWidth = appearance.BorderWidth;
            ButtonCornerRadius = appearance.ButtonCornerRadius;
            BorderColor = appearance.BorderColor;
            BlankButtonColor = appearance.BlankButtonColor;
            BlankButtonMouseOverColor = appearance.BlankButtonMouseOverColor;
            FontSize = appearance.FontSize;
            FontWeight = UI.Converters.FontWeightConverter.IndexToFontWeight(appearance.FontWeight);
            ActionButtonColor = appearance.ActionButtonColor;
            ActionButtonMouseOverColor = appearance.ActionButtonMouseOverColor;
            ShowActionButtonMouseOver = appearance.ShowActionButtonMouseOver;
            ButtonTextColor = appearance.ButtonTextColor;
            ToolbarIconColor = appearance.ToolbarIconColor;
            Blur = appearance.Blur;
        }

        public void ReloadAppearance(bool isDarkMode) => ApplyAppearance(_source.GetAppearance(isDarkMode));
    }

    internal sealed class MainWindowDataSource : IMainWindowDataSource
    {
        private readonly ButtonDatabase _buttons = new();
        private readonly ActionPageDatabase _pages = new();

        public bool TableExists(string table) => _buttons.TableExists(table);
        public int GetPageCount(string table) => _pages.GetSceneData(table)?.SceneCount ?? 1;
        public string? GetPageTitle(string table, int pageIndex) => _pages.GetActionPageData(table, pageIndex)?.ActionPageName;
        public IReadOnlyDictionary<int, ButtonData> GetButtons(string table, int pageIndex) => _buttons.GetButtonDataByPage(table, pageIndex);
        public ButtonData? GetButton(string table, int buttonId) => _buttons.GetButtonDataByID(buttonId, table);
        public bool ShouldReturnToFirstPage(string table) => _pages.GetAutoReturnToFirstPage(table);
        public Appearance? GetAppearance(bool isDarkMode) => AppearanceRepository.GetAppearanceSettingsByTheme(isDarkMode ? "Dark" : "Light").FirstOrDefault();
        public Convention? GetConventions() => ConventionRepository.GetAllConventions().FirstOrDefault();
    }
}