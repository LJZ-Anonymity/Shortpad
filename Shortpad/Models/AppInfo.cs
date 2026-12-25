using System.ComponentModel;
using System.Windows.Media;
using Shortpad.Helpers.UI;

namespace Shortpad.Models
{
    /// <summary>
    /// 应用信息模型：承载搜索结果展示与启动所需的所有信息。
    /// </summary>
    public class AppInfo : INotifyPropertyChanged
    {
        // 展示信息
        public string Name { get; set; }
        public string Location { get; set; }
        private ImageSource? _icon;
        private int _iconStarted;
        private static readonly SemaphoreSlim IconWorkers = new(4);
        internal Func<Task<ImageSource>>? IconLoader { get; set; }
        public ImageSource Icon
        {
            get
            {
                if (IconLoader != null && Interlocked.Exchange(ref _iconStarted, 1) == 0)
                {
                    var loader = IconLoader;
                    _ = Task.Run(async () =>
                    {
                        await IconWorkers.WaitAsync();
                        try
                        {
                            var image = await loader();
                            if (image == null) return;
                            if (image.CanFreeze && !image.IsFrozen) image.Freeze();
                            _icon = image;
                            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => OnPropertyChanged(nameof(Icon))));
                        }
                        catch { }
                        finally { IconWorkers.Release(); }
                    });
                }
                return _icon ?? Shortpad.UI.Media.LucideIcons.AppWindow;
            }
            set => _icon = value;
        }
        public string Tag { get; set; }

        // 搜索支持
        private string _searchText;
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (_searchText == value) return;
                _searchText = value;
                OnPropertyChanged(nameof(NameAndSearchText));
                OnPropertyChanged(nameof(TagAndSearchText));
            }
        }

        public HighlightTextData NameAndSearchText =>
            new HighlightTextData { Text = Name, Keyword = SearchText };

        public HighlightTextData TagAndSearchText =>
            new HighlightTextData { Text = Tag, Keyword = SearchText };

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string name)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
